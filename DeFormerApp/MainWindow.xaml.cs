using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace DeFormerApp;

public sealed partial class MainWindow : Window
{
    private static readonly string[] AudioExts = { ".wav", ".mp3", ".flac", ".m4a", ".ogg" };
    private static readonly string[] DirectExts = { ".wav", ".flac" }; // read natively by soundfile

    private readonly string _root;       // ...\DeFormer
    private readonly string _python;
    private readonly Audition audio=new();
    private CancellationTokenSource? pending;
    private string? _previewFolder;
    private static string Clock(TimeSpan t) => t.TotalHours>=1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"mm\:ss");
    private void StopPreview()
    {
        var last=pending;
        pending=null;
        last?.Cancel();
        listening=false; Listen.Content="Preview";
        StopButton.IsEnabled=false;
        PlaybackClock.Text="Stopped";
    }
    private void PreviewChanged(object sender, SelectionChangedEventArgs e)
    {
        if(StopButton==null || PlaybackClock==null)return;
        bool playing=pending!=null;
        StopPreview();
        SoloButton.IsEnabled=MuteButton.IsEnabled=PreviewStem.SelectedIndex>=0;
        if(playing && SoloButton.IsEnabled) Solo_Click(sender,e);
    }
    private void Stop_Click(object sender,RoutedEventArgs e)=>StopPreview();
    private void UpdateLevel()
    {
        if(Volume!=null && MuteButton!=null)
            audio.Level=MuteButton.IsChecked==true?0:(float)(Volume.Value/100);
    }
    private void Mute_Click(object sender,RoutedEventArgs e)=>UpdateLevel();
    private async void Solo_Click(object sender,RoutedEventArgs e)
    {
        if(_previewFolder==null || PreviewStem.SelectedItem is not string name)return;
        StopPreview();
        using var session=new CancellationTokenSource();
        pending=session;
        UpdateLevel();
        StopButton.IsEnabled=true;
        PlaybackClock.Text="Opening " + name;
        var timer=DispatcherQueue.CreateTimer();
        timer.Interval=TimeSpan.FromMilliseconds(200);
        timer.Tick+=(_,_)=>{
            if(pending==session) PlaybackClock.Text=Clock(audio.Position)+"  /  "+name+
                (MuteButton.IsChecked==true||Volume.Value==0?"  (muted)":"");
        };
        timer.Start();
        try
        {
            await audio.Play(Path.Combine(_previewFolder,name),session.Token);
            if(pending==session) PlaybackClock.Text="Finished  /  "+name;
        }
        catch(OperationCanceledException) when(session.IsCancellationRequested) {}
        catch(Exception ex)
        {
            if(pending==session){PlaybackClock.Text="Playback failed. "+ex.Message;Log(PlaybackClock.Text);}
        }
        finally
        {
            timer.Stop();
            if(pending==session){pending=null;StopButton.IsEnabled=false;}
        }
    }
    private async void LoadStems_Click(object sender,RoutedEventArgs e)
    {
        try
        {
            var picker=new FolderPicker();
            InitializeWithWindow.Initialize(picker,WindowNative.GetWindowHandle(this));
            picker.FileTypeFilter.Add("*");
            var folder=await picker.PickSingleFolderAsync();
            if(folder==null || !LoadStems.IsEnabled)return;
            var files=Directory.EnumerateFiles(folder.Path).Where(f=>DirectExts.Contains(Path.GetExtension(f).ToLowerInvariant())).OrderBy(f=>f).ToArray();
            if(files.Length==0){PlaybackClock.Text="Choose a folder containing WAV or FLAC files.";return;}
            ResetPreview();
            _previewFolder=folder.Path;
            foreach(var path in files)PreviewStem.Items.Add(Path.GetFileName(path));
            Empty.Visibility=Visibility.Collapsed;
            PreviewStem.SelectedIndex=0;
            PlaybackClock.Text="Loaded "+files.Length+" tracks";
        }
        catch(Exception ex){PlaybackClock.Text=ex.Message;}
    }
    private void ResetPreview()
    {
        StopPreview();
        PreviewStem.Items.Clear();
        Empty.Visibility = Visibility.Visible;
        _previewFolder = null;
        SoloButton.IsEnabled = MuteButton.IsEnabled = false;
    }
    private string? _songPath;
    private string? _lastOutput;
    private string _outputDir = "";
    private Process? _proc;
    private bool _cancelled;
    private DispatcherQueueTimer? _timer;
    private readonly Stopwatch elapsed=new();
    private TimeSpan? estimatedTotal;
    private string ProcessingStatus()
    {
        var now=elapsed.Elapsed;
        var eta=estimatedTotal is not TimeSpan total ? "Estimating time" :
            total>now ? "About "+Clock(total-now)+" left" : "Finishing";
        return Clock(now)+" elapsed"+_progressText+"  /  "+eta;
    }
    private string _progressText = "";
    private static readonly Regex ProgressRx = new(@"^\[progress\]\s+(\d+)/(\d+)", RegexOptions.Compiled);

    // Returns true if the line was a "[progress] i/N" line (and updates the progress bar).
    private bool TryProgress(string line)
    {
        var m = ProgressRx.Match(line);
        if (!m.Success) return false;
        var i = int.Parse(m.Groups[1].Value);
        var n = Math.Max(1, int.Parse(m.Groups[2].Value));
        Progress.IsIndeterminate = false;
        Progress.Minimum = 0;
        Progress.Maximum = n;
        Progress.Value = Math.Min(i, n);
        if(i>0) estimatedTotal=elapsed.Elapsed*(n/(double)i);
        _progressText = " - window " + i + " of " + n + " (" + (100 * i / n) + "%)";
        return true;
    }

    private IEnumerable<CheckBox> Instruments => InstrumentGrid.Children.OfType<CheckBox>();
    private CheckBox[] SelectedInstruments => Instruments.Where(c => c.IsChecked == true).ToArray();

    private void RefreshInstruments()
    {
        var chosen = SelectedInstruments;
        int count = chosen.Length, total = Instruments.Count();
        SelectedCount.Text = $"{count} of {total}";
        StemDone.IsEnabled = count > 0;
        Threshold.IsEnabled = StemsBox.IsEnabled && count == total;
        StemSummary.Text = count switch
        {
            0 => "Choose instruments",
            1 => (string)chosen[0].Content,
            _ => count == total ? $"All {total} instruments" : $"{count} of {total} instruments"
        };
        StemHint.Text = count == 0 ? "Check at least one instrument to continue."
            : count == total ? "Set Skip below to Off to keep all tracks."
            : "Only checked tracks will be saved, even quiet ones.";
        ToolTipService.SetToolTip(StemsBox, count == 0 ? StemHint.Text :
            string.Join(", ", chosen.Select(c => (string)c.Content)));
    }

    private void SetInstruments(bool selected)
    {
        foreach (var box in Instruments) box.IsChecked = selected;
        RefreshInstruments();
    }

    private void SelectAll_Click(object sender, RoutedEventArgs e) => SetInstruments(true);
    private void ClearStems_Click(object sender, RoutedEventArgs e) => SetInstruments(false);
    private void Instrument_Click(object sender, RoutedEventArgs e) => RefreshInstruments();
    private void StemDone_Click(object sender, RoutedEventArgs e) => StemFlyout.Hide();

    public MainWindow()
    {
        InitializeComponent();
        CropSurface.PointerPressed += CropDown;
        CropSurface.PointerMoved += CropMove;
        CropSurface.PointerReleased += CropUp;
        CropSurface.PointerCaptureLost += CropLost;
        CropSurface.SizeChanged += (_,_) => DrawCrop();
        SystemBackdrop = new MicaBackdrop();
        AppWindow.Resize(new Windows.Graphics.SizeInt32(1060, 894));

        if (File.Exists(Path.Combine(AppContext.BaseDirectory,"Jonz.ico")))
            AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory,"Jonz.ico"));
        RefreshInstruments();
        var baseDir = AppContext.BaseDirectory.TrimEnd('\\');
        var parent = Directory.GetParent(baseDir)?.FullName ?? "";
        _root = parent;
        _python = Path.Combine(_root, ".venv", "Scripts", "python.exe");

        if (!File.Exists(Path.Combine(_root, "models", "deformer_s.pt")) &&
            File.Exists(Path.Combine(_root, "models", "deformer_m.pt"))) ModelBox.SelectedIndex = 0;
        var desk = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
        var stems = Path.Combine(desk, "Jonz Stems");
        if (!string.IsNullOrEmpty(desk)) SetOutput(stems);
        else SetOutput("");

        Log(File.Exists(_python) ? "Ready. Drop a song on this window or press Browse." : "ERROR: Python environment not found at " + _python);
        StartButton.IsEnabled = false;
        Root.Loaded += CheckGpu;
        Closed += (_, _) => { StopPreview(); try { if (_proc is { HasExited: false }) _proc.Kill(true); } catch { } };
    }

    private bool _gpuOk;
    private async Task<string> Helper(string script,string arg, string? extra=null)
    {
        var psi=new ProcessStartInfo(_python) { WorkingDirectory=_root,UseShellExecute=false,
            CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,
            StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8 };
        psi.Environment["PYTHONIOENCODING"]="utf-8";
        psi.ArgumentList.Add("-B");
        psi.ArgumentList.Add(Path.Combine(_root,script));
        psi.ArgumentList.Add(arg);
        if(extra!=null) psi.ArgumentList.Add(extra);
        using var proc=Process.Start(psi)!;
        var stdout=proc.StandardOutput.ReadToEndAsync();
        var stderr=proc.StandardError.ReadToEndAsync();
        await proc.WaitForExitAsync();
        if(proc.ExitCode!=0) throw new Exception((await stderr).Trim());
        return (await stdout).Trim();
    }
    private async void CheckGpu(object sender,RoutedEventArgs e)
    {
        Root.Loaded -= CheckGpu;
        try
        {
            if(!File.Exists(_python)) throw new Exception("Run Setup.cmd in the extracted Jonz Stem Studio folder.");
            string report=await Helper("engine.py","--probe");
            Gpu.Text=report.Split('\n')[0].Trim();
            ToolTipService.SetToolTip(Gpu, report);
            Log(report);
            var medium=(ComboBoxItem)ModelBox.Items[0];
            var small=(ComboBoxItem)ModelBox.Items[1];
            medium.IsEnabled=File.Exists(Path.Combine(_root,"models","deformer_m.pt")) && !report.Contains("Under 5 GiB") && !report.Contains("Use Small.");
            small.IsEnabled=File.Exists(Path.Combine(_root,"models","deformer_s.pt"));
            if(!medium.IsEnabled && !small.IsEnabled) throw new Exception("Run Setup.cmd and install the Small model.");
            ModelBox.SelectedIndex=small.IsEnabled?1:0;
            _gpuOk=true;
            StartButton.IsEnabled=true;
            if(report.Contains("Under 5 GiB")) StatusText.Text="Low GPU memory. Small may run out.";
        }
        catch(Exception ex)
        {
            Gpu.Text="Setup required";
            StatusText.Text="Check setup and your NVIDIA driver. See processing log.";
            Log(ex.Message); Details.IsExpanded=true;
        }
    }
    private void VolumeChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        UpdateLevel();
    }
    private async void About_Click(object sender,RoutedEventArgs e)
    {
        var content=new StackPanel{Spacing=10};
        content.Children.Add(new TextBlock{Text="Jonz Stem Studio 0.1 Beta 6\nIndependent Windows front end for Meta DeFormer.\nNoncommercial use only. CC BY-NC 4.0.",TextWrapping=TextWrapping.Wrap});
        foreach(string file in new[]{"NOTICE.md","LICENSE"})
        {
            var link=new Button{Content=file=="LICENSE"?"Read license":"Credits and changes"};
            link.Click+=(_,_)=>Process.Start(new ProcessStartInfo("notepad.exe"){ArgumentList={Path.Combine(_root,file)}});
            content.Children.Add(link);
        }
        content.Children.Add(new HyperlinkButton{Content="Meta DeFormer project", NavigateUri=new Uri("https://facebookresearch.github.io/DeFormer/")});
        await new ContentDialog{XamlRoot=Root.XamlRoot,RequestedTheme=ElementTheme.Dark,Title="About Jonz",Content=content,CloseButtonText="Close"}.ShowAsync();
    }
    private async void LoadWave(string path)
    {
        Wave.Children.Clear(); WaveInfo.Text="";
        durationMs=0; SetRange(0,0);
        if(!File.Exists(_python)) return;
        try
        {
            var lines=(await Helper("envelope.py",path,DirectExts.Contains(Path.GetExtension(path).ToLowerInvariant()) ? null : FindFfmpeg())).Split('\n');
            if(path!=_songPath) return;
            var peaks=lines[1].Trim().Split(' ').Select(int.Parse).ToArray();
            double scale=60.0/Math.Max(1,peaks.Max()),step=720.0/peaks.Length;
            var color=new SolidColorBrush(Windows.UI.Color.FromArgb(255,116,229,207));
            for(int i=0;i<peaks.Length;i++)
            {
                double height=Math.Max(1,peaks[i]*scale);
                var bar=new Microsoft.UI.Xaml.Shapes.Rectangle{Width=step*0.7,Height=height,Fill=color};
                Canvas.SetLeft(bar,i*step); Canvas.SetTop(bar,(64-height)/2);
                Wave.Children.Add(bar);
            }
            WaveInfo.Text=lines[0].Trim();
            durationMs=long.Parse(lines[2]); SetRange(0,durationMs);
        }
        catch(Exception){if(path==_songPath)WaveInfo.Text="Waveform unavailable";}
    }
    private void SetOutput(string path)
    {
        _lastOutput = null;
        _outputDir = path;
        OutputBox.Text = string.IsNullOrEmpty(path) ? "(next to the song, in a \"DeFormer stems\" folder)" : path;
    }

    private void Log(string line)
    {
        LogText.Text += (LogText.Text.Length == 0 ? "" : "\n") + line;
        LogScroll.UpdateLayout();
        LogScroll.ChangeView(null, LogScroll.ScrollableHeight, null);
    }

    private void SetSong(string path)
    {
        if(!BrowseSongButton.IsEnabled)return;
        _lastOutput = null;
        ResetPreview();
        _songPath = path;
        SongTitle.Text = Path.GetFileName(path);
        SongPathText.Text = path;
        Log("Song: " + path);
        LoadWave(path);
        if(!DirectExts.Contains(Path.GetExtension(path).ToLowerInvariant()) && FindFfmpeg()==null) {
            StatusText.Text="FFmpeg required. Choose WAV or FLAC, or install FFmpeg and restart.";
            StartButton.IsEnabled=false;
        } else if(_gpuOk) { StartButton.IsEnabled=true; StatusText.Text="Ready"; }
    }

    private void SetBusy(bool busy)
    {
        StartButton.IsEnabled = !busy;
        CancelButton.IsEnabled = busy;
        LoadStems.IsEnabled = !busy;
        BrowseSongButton.IsEnabled = !busy;
        DrawCrop();
        BrowseOutButton.IsEnabled = !busy;
        ModelBox.IsEnabled = !busy;
        FormatBox.IsEnabled = !busy;
        StemsBox.IsEnabled = !busy;
        RefreshInstruments();
        Progress.IsIndeterminate = busy;
        if (!busy) Progress.Value = 0;
    }

    // ---------- drag and drop ----------
    private void Root_DragOver(object sender, DragEventArgs e)
    {
        if (e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            e.AcceptedOperation = DataPackageOperation.Copy;
            e.DragUIOverride.Caption = "Use this song";
        }
    }

    private async void Root_Drop(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
        var items = await e.DataView.GetStorageItemsAsync();
        var file = items.OfType<StorageFile>().FirstOrDefault(f => AudioExts.Contains(Path.GetExtension(f.Path).ToLowerInvariant()));
        if (file == null) { Log("Dropped item is not a supported audio file (wav, mp3, flac, m4a, ogg)."); return; }
        if (_proc is { HasExited: false }) { Log("Busy — wait or cancel first."); return; }
        SetSong(file.Path);
    }

    // ---------- pickers ----------
    private async void BrowseSong_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker();
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
        foreach (var x in AudioExts) picker.FileTypeFilter.Add(x);
        var f = await picker.PickSingleFileAsync();
        if (f != null) SetSong(f.Path);
    }

    private async void BrowseOut_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker();
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
        picker.FileTypeFilter.Add("*");
        var f = await picker.PickSingleFolderAsync();
        if (f != null) SetOutput(f.Path);
    }

    private void OpenOut_Click(object sender, RoutedEventArgs e)
    {
        var dir = _lastOutput ?? ResolveOutputRoot();
        try
        {
            Directory.CreateDirectory(dir);
            var stemDir = _songPath == null ? null : Path.Combine(dir, Path.GetFileNameWithoutExtension(_songPath));
            var open = _previewFolder ?? (stemDir != null && Directory.Exists(stemDir) ? stemDir : dir);
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + open + "\"") { UseShellExecute = true });
        }
        catch (Exception ex) { Log("Could not open folder: " + ex.Message); }
    }

    private string ResolveOutputRoot()
    {
        if (!string.IsNullOrEmpty(_outputDir)) return _outputDir;
        if (_songPath != null) return Path.Combine(Path.GetDirectoryName(_songPath)!, "DeFormer stems");
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Stems");
    }

    // ---------- run ----------
    private static string? FindFfmpeg()
    {
        foreach (var d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            try { var p = Path.Combine(d.Trim('"'), "ffmpeg.exe"); if (File.Exists(p)) return p; } catch { }
        }
        try
        {
            var wg = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WinGet", "Packages");
            if (Directory.Exists(wg))
                return Directory.EnumerateFiles(wg, "ffmpeg.exe", SearchOption.AllDirectories).FirstOrDefault();
        }
        catch { }
        return null;
    }

    private async void Start_Click(object sender, RoutedEventArgs e)
    {
        if (_songPath == null || !File.Exists(_songPath)) { StatusText.Text="Choose a song first."; Log("Pick or drop a song first."); return; }
        if (!File.Exists(_python)) { Log("Python environment missing: " + _python); return; }
        var model = (string)((ComboBoxItem)ModelBox.SelectedItem).Tag;
        var fmt = (string)((ComboBoxItem)FormatBox.SelectedItem).Tag;
        var selected = SelectedInstruments;
        if (selected.Length == 0) { StatusText.Text = "Choose at least one instrument."; StemFlyout.ShowAt(StemsBox); return; }
        var stemList = selected.Length == Instruments.Count() ? null : string.Join(",", selected.Select(c => (string)c.Tag));
        var threshold = (string)((ComboBoxItem)Threshold.SelectedItem).Tag;
        bool skipSilent = stemList == null && threshold != "off";
        var ckpt = Path.Combine(_root, "models", model);
        if (!File.Exists(ckpt)) { Log("Run Setup.cmd to download this model. Missing file: " + ckpt); return; }

        if(durationMs>0 && !ValidRange) { StatusText.Text="Check crop times."; return; }
        bool crop=ValidRange && (fromMs>0 || toMs<durationMs);
        var outRoot = ResolveOutputRoot();
        if(crop)
        {
            Log($"Selection: {Stamp(fromMs)} to {Stamp(toMs)}");
            outRoot=Path.Combine(outRoot,$"Clip-{Stamp(fromMs)}-to-{Stamp(toMs)}".Replace(':','-'));
        }
        string? tempDir = null;
        var input = _songPath;
        _cancelled = false;
        _progressText = "";
        ResetPreview();
        SetBusy(true);
        StatusText.Text = "Working...";
        try
        {
            var songDir = Path.Combine(outRoot, Path.GetFileNameWithoutExtension(input));
            if (Directory.Exists(songDir) || File.Exists(songDir))
                outRoot = Path.Combine(outRoot, "Take-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
            Directory.CreateDirectory(outRoot);
            _lastOutput = outRoot;
            var ext = Path.GetExtension(input).ToLowerInvariant();
            if (!DirectExts.Contains(ext))
            {
                var ff = FindFfmpeg();
                if (ff == null) { StatusText.Text = "FFmpeg required"; Log("ffmpeg not found; cannot read " + ext + " files. Use WAV or FLAC."); return; }
                tempDir = Path.Combine(Path.GetTempPath(), "DeFormer_" + Guid.NewGuid().ToString("N")[..8]);
                Directory.CreateDirectory(tempDir);
                var wav = Path.Combine(tempDir, Path.GetFileNameWithoutExtension(input) + ".wav");
                Log("Converting " + ext + " to WAV with ffmpeg...");
                var cv = new ProcessStartInfo(ff) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
                foreach (var a in new[] { "-y", "-hide_banner", "-loglevel", "error", "-i", input, "-vn", "-c:a", "pcm_f32le", wav }) cv.ArgumentList.Add(a);
                using (var c = Process.Start(cv)!)
                {
                    _proc = c;
                    var err = await c.StandardError.ReadToEndAsync();
                    await c.WaitForExitAsync();
                    if (_cancelled) { StatusText.Text = "Cancelled"; Log("Cancelled."); return; }
                    if (c.ExitCode != 0 || !File.Exists(wav)) { StatusText.Text = "Conversion failed"; Log("ffmpeg failed: " + err); return; }
                }
                input = wav;
            }

            Log("Model: " + model + "   Stems: " + (stemList ?? (skipSilent ? "all (silent ones skipped)" : "all 12 (keep all)")) + "   Output: " + outRoot);
            Log("Loading model in low-memory mode. Processing time varies by GPU.");
            var psi = new ProcessStartInfo(_python)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                WorkingDirectory = _root,
            };
            psi.Environment["PYTHONIOENCODING"] = "utf-8";
            psi.Environment["PYTHONUNBUFFERED"] = "1";
            psi.Environment.Remove("JONZ_RANGE_MS");
            if(crop) psi.Environment["JONZ_RANGE_MS"]=$"{fromMs},{toMs}";
            psi.Environment["DEFORMER_SILENT_DB"] = skipSilent ? threshold : "-45";
            psi.Environment["DEFORMER_SKIP_SILENT"] = skipSilent ? "1" : "0";
            if (stemList != null) psi.Environment["DEFORMER_ONLY_STEMS"] = stemList;
            else psi.Environment.Remove("DEFORMER_ONLY_STEMS");
            foreach (var a in new[] { "-u", Path.Combine(_root, "engine.py"), "--ckpt", ckpt, input, "-o", outRoot, "--format", fmt }) psi.ArgumentList.Add(a);
            if (stemList != null) { psi.ArgumentList.Add("--stems"); psi.ArgumentList.Add(stemList); }

            var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
            p.OutputDataReceived += (_, a) => { if (a.Data != null) DispatcherQueue.TryEnqueue(() => { if (!TryProgress(a.Data)) Log(a.Data); }); };
            p.ErrorDataReceived += (_, a) => { if (a.Data != null) DispatcherQueue.TryEnqueue(() => { if (!TryProgress(a.Data)) Log(a.Data); }); };
            estimatedTotal=null; elapsed.Restart();
            _timer = DispatcherQueue.CreateTimer();
            _timer.Interval = TimeSpan.FromSeconds(1);
            _timer.Tick += (_, _) => StatusText.Text = ProcessingStatus();
            _timer.Start();
            p.Start();
            _proc = p;
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            await Task.Run(() => p.WaitForExit());
            _timer.Stop();

            if (_cancelled) { Log("Cancelled."); StatusText.Text = "Cancelled"; return; }
            if (p.ExitCode != 0) { Log("Failed (exit code " + p.ExitCode + ")."); StatusText.Text = "Failed. See processing log."; Details.IsExpanded=true; return; }

            var stemDir = Path.Combine(outRoot, Path.GetFileNameWithoutExtension(_songPath));
            Log("Done in " + Clock(elapsed.Elapsed) + ". Stems saved to:");
            Log(stemDir);
            if (!Directory.Exists(stemDir) || Directory.GetFiles(stemDir).Length == 0)
                Log("No stems passed the filter. Set Skip below to Off or a lower threshold.");
            if (Directory.Exists(stemDir))
                foreach (var f in Directory.GetFiles(stemDir).OrderBy(x => x))
                    Log("   " + Path.GetFileName(f) + "  (" + new FileInfo(f).Length / 1024 / 1024 + " MB)");
            _previewFolder = stemDir;
            if (Directory.Exists(stemDir))
                foreach (var file in Directory.GetFiles(stemDir, "*." + fmt).OrderBy(x => x))
                    PreviewStem.Items.Add(Path.GetFileName(file));
            if (PreviewStem.Items.Count > 0) { Empty.Visibility = Visibility.Collapsed; PreviewStem.SelectedIndex = 0; }
            StatusText.Text = "Done";
        }
        catch (Exception ex)
        {
            Log("Error: " + ex.Message);
            StatusText.Text = "Error";
        }
        finally
        {
            _timer?.Stop();
            _proc = null;
            if (tempDir != null) { try { Directory.Delete(tempDir, true); } catch { } }
            SetBusy(false);
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        _cancelled = true;
        try { if (_proc is { HasExited: false }) _proc.Kill(true); } catch (Exception ex) { Log("Cancel: " + ex.Message); }
    }
}
