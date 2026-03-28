using Microsoft.Web.WebView2.Core;
using System.Windows;

namespace YAuthorization
{
    public partial class AuthWindow : Window
    {
        public string? _token = null;
        public event Action<string>? OnAuth;
        public event Action? ClosedWithoutToken;

        public AuthWindow(string clientId)
        {
            InitializeComponent();
            InitializeAuthorzationPage(clientId);

            Closing += AuthWindow_Closing;
            
            Show();
        }

        private void AuthWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            if (string.IsNullOrEmpty(_token))
                ClosedWithoutToken?.Invoke();
        }

        private async void InitializeAuthorzationPage(string clientId)
        {
            await WebView.EnsureCoreWebView2Async();

            WebView.CoreWebView2.DOMContentLoaded += InjectAuthenticationKeySearchScript;
            WebView.CoreWebView2.WebMessageReceived += RecieveAutenthicationKey;

            WebView.CoreWebView2.Navigate($"https://oauth.yandex.ru/authorize?response_type=token&client_id={clientId}");
        }

        private void RecieveAutenthicationKey(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            _token = e.TryGetWebMessageAsString();

            OnAuth?.Invoke(_token);

            Close();
        }

        private async void InjectAuthenticationKeySearchScript(object? sender, CoreWebView2DOMContentLoadedEventArgs e)
        {
            var result = await WebView.ExecuteScriptAsync(@"
                var elements = document.getElementsByClassName('verification-code-flow-token-output');

                if (elements.length)
                    window.chrome.webview.postMessage(elements[0].innerText);
            ");
        }
    }
}