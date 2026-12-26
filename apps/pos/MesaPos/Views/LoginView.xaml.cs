// MESA POS — owner login overlay
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace MesaPos.Views;

public partial class LoginView : UserControl
{
    public LoginView()
    {
        InitializeComponent();
    }

    /// <summary>Micro-motion entrance: fade up on first show.</summary>
    public void PlayEntrance()
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var fade = new DoubleAnimation(0, 1, new Duration(TimeSpan.FromMilliseconds(420)))
        {
            EasingFunction = ease,
        };
        var shift = new DoubleAnimation(18, 0, new Duration(TimeSpan.FromMilliseconds(420)))
        {
            EasingFunction = ease,
        };
        Card.BeginAnimation(OpacityProperty, fade);
        CardShift.BeginAnimation(TranslateTransform.YProperty, shift);
    }

    public void SetBusy(bool busy, string status = "")
    {
        SignInButton.IsEnabled = !busy;
        SignInButton.Content = busy ? "Signing in…" : "Sign in";
        StatusText.Foreground = (System.Windows.Media.Brush)Application.Current.Resources["B.Sub"];
        StatusText.Text = status;
        EmailBox.IsEnabled = !busy;
        PasswordBox.IsEnabled = !busy;
    }

    public void ShowError(string message)
    {
        StatusText.Foreground = (System.Windows.Media.Brush)Application.Current.Resources["B.Err"];
        StatusText.Text = message;
    }

    public void ClearStatus()
    {
        StatusText.Text = "";
    }
}
