using System.Diagnostics;
using System.Windows;

namespace YD.Backup.Wpf
{
    public partial class AboutWindow : Window
    {
        private bool isCLosing = false;

        public AboutWindow()
        {
            InitializeComponent();

            Closing += AboutWindow_Closing;
            Deactivated += AboutWindow_Deactivated;
            SayThanks_Button.Click += SayThanks_Button_Click;
            GoToWebSite_Button.Click += GoToWebSite_Button_Click;
        }

        private void SayThanks_Button_Click(object sender, RoutedEventArgs e)
        {
            Process.Start(new ProcessStartInfo
            {
                UseShellExecute = true,
                FileName = "https://pay.cloudtips.ru/p/982d3ecd",
            });
        }

        private void GoToWebSite_Button_Click(object sender, RoutedEventArgs e)
        {
            Process.Start(new ProcessStartInfo
            {
                UseShellExecute = true,
                FileName = "https://github.com/ATRedline/ATRBackupTool",
            });
        }

        private void AboutWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            isCLosing = true;
        }

        private void AboutWindow_Deactivated(object? sender, EventArgs e)
        {
            if (!isCLosing)
                Close();
        }
    }
}
