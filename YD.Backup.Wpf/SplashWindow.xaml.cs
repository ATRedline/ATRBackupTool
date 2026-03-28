using System.Windows;

namespace YD.Backup
{
    public partial class SplashWindow : Window
    {
        public SplashWindow(string text)
        {
            InitializeComponent();

            LabelText.Text = text;
        }
    }
}
