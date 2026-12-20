using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace DeFormerApp;

public sealed partial class MainWindow
{
    private long durationMs, fromMs, toMs, anchor;
    private uint? dragging;
    private bool editing, listening;
    private bool ValidRange => fromMs>=0 && toMs>fromMs && toMs<=durationMs;
    private static string Stamp(long ms) => $"{ms/60000}:{ms/1000%60:00}.{ms%1000:000}";
    private static long ParseStamp(string value)
    {
        var fields=value.Trim().Split(':');
        if(fields.Length>2 || !decimal.TryParse(fields[^1].Replace(',','.'),NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture,out var sec) || sec>int.MaxValue) return -1;
        int min=0;
        if(fields.Length==2 && (sec>=60 || !int.TryParse(fields[0],NumberStyles.None,CultureInfo.InvariantCulture,out min)))return -1;
        return min*60000L+(long)Math.Round(sec*1000);
    }
    private void DrawCrop()
    {
        if(CropBar==null || CropLabel==null)return;
        CropSurface.IsHitTestVisible=CropBar.IsEnabled=durationMs>0 && BrowseSongButton.IsEnabled;
        double scale=ValidRange ? CropSurface.ActualWidth/durationMs : 0;
        ShadeLeft.Width=ValidRange ? fromMs*scale : 0;
        ShadeRight.Width=ValidRange ? (durationMs-toMs)*scale : 0;
        Listen.IsEnabled=ValidRange;
        CropLabel.Text=durationMs==0 ? "Drag to select" : !ValidRange ? "Check start and end" :
            toMs-fromMs==durationMs ? "Drag to select" : Stamp(toMs-fromMs)+" selected";
    }
    private void SetRange(long start,long end)
    {
        if(listening)StopPreview();
        editing=true;
        fromMs=start; toMs=end;
        CropStart.Text=Stamp(start); CropEnd.Text=Stamp(end);
        editing=false;
        DrawCrop();
    }
    private void CropTyped(object sender,TextChangedEventArgs e)
    {
        if(editing || durationMs==0)return;
        if(listening)StopPreview();
        fromMs=ParseStamp(CropStart.Text); toMs=ParseStamp(CropEnd.Text);
        DrawCrop();
    }
    private void Full_Click(object sender,RoutedEventArgs e)=>SetRange(0,durationMs);
    private long At(PointerRoutedEventArgs e)=>(long)Math.Round(durationMs*
        Math.Clamp(e.GetCurrentPoint(CropSurface).Position.X/Math.Max(1,CropSurface.ActualWidth),0,1));
    private void CropDown(object sender,PointerRoutedEventArgs e)
    {
        if(dragging!=null || !e.GetCurrentPoint(CropSurface).Properties.IsLeftButtonPressed)return;
        if(!CropSurface.CapturePointer(e.Pointer))return;
        dragging=e.Pointer.PointerId;
        anchor=At(e);
        e.Handled=true;
    }
    private void CropMove(object sender,PointerRoutedEventArgs e)
    {
        if(dragging!=e.Pointer.PointerId)return;
        var point=At(e);
        if(point!=anchor) SetRange(Math.Min(anchor,point),Math.Max(anchor,point));
        e.Handled=true;
    }
    private void CropUp(object sender,PointerRoutedEventArgs e)
    {
        if(dragging!=e.Pointer.PointerId)return;
        CropMove(sender,e);
        dragging=null;
        CropSurface.ReleasePointerCapture(e.Pointer);
    }
    private void CropLost(object sender,PointerRoutedEventArgs e)=>dragging=null;
    private async void Listen_Click(object sender,RoutedEventArgs e)
    {
        if(_songPath==null || !ValidRange)return;
        bool stop=listening;
        StopPreview();
        if(stop)return;
        using var session=new CancellationTokenSource();
        pending=session;
        listening=true;
        Listen.Content="Stop";
        UpdateLevel();
        try { await audio.Play(_songPath,session.Token,fromMs,toMs-fromMs); }
        catch(OperationCanceledException) when(session.IsCancellationRequested){}
        catch(Exception ex){if(pending==session){StatusText.Text="Preview unavailable. See log."; Log(ex.Message);}}
        finally { if(pending==session){pending=null; listening=false; Listen.Content="Preview";} }
    }
}
