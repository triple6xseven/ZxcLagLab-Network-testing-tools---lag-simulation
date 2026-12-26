using System.Windows;
using System.Windows.Controls;
using System.Windows.Shell;

partial class Win
{
    void ApplyCaptionMode()
    {
        if(caption==null)return;
        caption.Visibility=S.CustomCaption?Visibility.Visible:Visibility.Collapsed;
        if(caption.Parent is Grid root)root.RowDefinitions[0].Height=new GridLength(S.CustomCaption?36:0);
        WindowStyle=S.CustomCaption?WindowStyle.None:WindowStyle.SingleBorderWindow;
        WindowChrome.SetWindowChrome(this,S.CustomCaption?new WindowChrome{CaptionHeight=36,ResizeBorderThickness=new Thickness(6),GlassFrameThickness=new Thickness(0),UseAeroCaptionButtons=false}:null);
        ScheduleChromeInsets();
    }
}
