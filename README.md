# Jonz Stem Studio

**Windows x64 · 0.1 Beta 6 · Noncommercial use only**

Separate a song into 12 instrument families with Meta's DeFormer. Choose any combination of the 12 instruments in either model. Listen to one exported stem at a time with Solo, Mute and Stop.

## Noncommercial notice

Jonz Stem Studio is a free, independent Windows front end for Meta's DeFormer 12-stem separation. DeFormer code and model weights are by Meta and affiliates and are licensed under **CC BY-NC 4.0 (Attribution-NonCommercial)**. **Use is noncommercial only.** Setup asks you to type YES to agree. This project is not affiliated with, sponsored by or endorsed by Meta. See [LICENSE](LICENSE), [NOTICE.md](NOTICE.md), [THIRD_PARTY.md](THIRD_PARTY.md) and [UPSTREAM.md](UPSTREAM.md).

## System requirements (Beta 6)

These are suggestions from one test PC, not tested minimums.

- **OS:** Windows 11 x64.
- **CPU / RAM:** Core i5 or Ryzen 5 with 16 GB RAM recommended. Core i7 or Ryzen 7 with 32 GB RAM is comfortable.
- **GPU:** NVIDIA GPU with CUDA and native hardware BF16 support, plus a recent driver. Tested on an RTX 5060 8 GB with driver 610.88. System RAM cannot substitute for GPU memory. There is no CPU-only, AMD, Intel or Mac backend in Beta 6.
- **Disk:** setup requires 8 GiB free at the install location. 20 GB free on an SSD is recommended. A finished install with the app, Python environment and both models is about 5.5 GB. The Windows ZIP is about 65 MB.
- **Internet:** needed for setup (PyTorch, PyPI packages and model downloads). Installed models run offline.
- **Software:** 64-bit Python 3.12 (on PATH or via the Windows Python launcher) and the Microsoft Visual C++ x64 Redistributable if it is missing. The prebuilt ZIP includes the .NET runtime. Building from source needs the .NET 8 x64 SDK.
- **Audio files:** WAV and FLAC work directly. MP3, M4A and OGG need FFmpeg installed.

| GPU memory | Model guidance |
| --- | --- |
| 4 GB | Experimental. May run out of memory even with Small. |
| 6 GB | Fast / Small target only. Unverified. |
| 8 GB | Recommended tested class. Small and Medium work. Short tone test peak reserved memory was 3.98 GiB (Small) and 6.12 GiB (Medium). |
| 12 GB and above | Expected to run both models. Untested. |

Instrument identification can still be wrong, and stems can contain bleed from other instruments.

## Install on Windows

Choose **Jonz-Stem-Studio-0.1-beta6-win-x64.zip** for the prebuilt app. The source ZIP is for developers. The Windows package includes the desktop app and its .NET runtime, but downloads Python packages and the selected models during setup.


A one-second stereo tone test on the RTX 5060 with driver 610.88 used the Balanced profile. Peak reserved GPU memory was 3.98 GiB for Small and 6.12 GiB for Medium. Real songs and other applications can change memory use. At launch and before separating, the app checks the GPU. Under 5 GiB total uses Minimal. Under 7.5 GiB total or 6.5 GiB free uses Compact. Otherwise it uses Balanced. See the processing log for the settings.

### Setup

1. Use Windows 11 x64, a recent NVIDIA driver and an NVIDIA GPU with hardware BF16 support. Development testing used an 8 GB RTX 5060. Other cards are unverified. No CPU mode in this beta.
2. Install [64-bit Python 3.12](https://www.python.org/downloads/windows/) with PATH or the Python launcher and the [Microsoft Visual C++ x64 runtime](https://aka.ms/vs/17/release/vc_redist.x64.exe) if missing. **Source ZIP only** requires the [.NET 8 x64 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) for the first build. Use the SDK, not just the runtime.
3. Extract the complete ZIP into a short, writable, permanent folder. Read [NOTICE.md](NOTICE.md) and [LICENSE](LICENSE).
4. Double-click **Setup.cmd**. Type YES if you agree to noncommercial use. Choose Small, Medium or both. Start with Small. Setup uses the prebuilt app or compiles it from source, creates a private Python environment, installs packages, verifies the GPU, downloads the requested weights and checks SHA-256. Allow several GB and internet access during setup. Small is about 184 MB and Medium 610 MB. Setup checks for 8 GiB free as a starting allowance. The desktop shortcut is optional. Avoid synced folders. Do not move the environment after installation.
5. Open **Jonz Stem Studio** from the desktop shortcut or run app/JonzStemStudio.exe. Keep the extracted folder in place.

## First separation

Drop a short WAV or FLAC into the window. Choose the Small model, Bass and WAV, then select **Separate Stems**. Click **Open Output Folder** to find the result. Choose an exported stem and press **Solo** to listen. Mute affects preview only. While playing, select another file to audition it from the beginning. Load stems reopens a WAV or FLAC folder without separating the song again. The processing timer estimates the remaining time from completed windows.

### Crop a song

Choose audio and wait for the waveform. Drag across it in either direction or type **Start** and **End** as minutes:seconds (for example, 1:12.500) or seconds. Click **Preview** to hear the range, then choose instruments and start separation. **Full song** resets the range. Each new song starts with the full duration selected.

Only the selected section goes through the model. Clip exports go under a time-labeled folder inside the output directory. The original stays unchanged. Compressed files may need a full temporary decode for waveform display and conversion. Preview support depends on installed Windows audio codecs.

### Choose instruments

Open **Instruments** and uncheck tracks you want to leave out. Alternatively, click **Clear**, check just the instruments you want, then click **Done**. For a rock song, try Vocals, Drums, Bass and Electric Guitar. With fewer than 12 checked, every selected track is saved even if quiet or silent. **Select all** restores automatic filtering if a threshold is set. Selection controls the files you receive. The model may still assign a sound to an unchecked track.

The default destination is Jonz Stems in Music when available. Repeat exports use separate take folders. WAV output uses 32-bit floating point and FLAC uses 24-bit PCM. The default filter keeps a whole stem when at least six half-second windows reach -45 dBFS RMS (three seconds total), or one window reaches -33 dBFS RMS. Short clips require at most the available full windows. Lower the threshold for quieter material. This is a loudness estimate and may miss faint or brief parts. The filter applies only when all 12 instruments are selected. Set **Skip below** to **Off** to keep all 12. For MP3, M4A and OGG, install FFmpeg separately on PATH or convert to WAV first.

## Troubleshooting

- Run Setup.cmd again to add a model. If a checksum fails, move the damaged checkpoint out of models and retry. Use only the official unmodified weights.
- Close GPU-intensive programs if memory runs low. Small with one stem is a useful first test. The low-memory runner keeps the four-second model windows and uses smaller batches inside the network.
- The model splits instrument families, so leakage and artifacts can occur. A quiet file does not prove an instrument is absent.
- To uninstall, close the app, save any exports stored inside the install folder elsewhere, then run Uninstall.cmd to remove the matching desktop shortcut. Delete the extracted folder manually to remove the environment and models. Music/Jonz Stems and the pip cache remain. Shared Python, .NET and FFmpeg installations are left alone.

The waveform is a normalized overview of the source, not a loudness meter. Files that require conversion may show no waveform until converted externally. The preview level does not change exports.

This beta processes audio locally. It does not upload your recordings. Use material you have permission to process.
