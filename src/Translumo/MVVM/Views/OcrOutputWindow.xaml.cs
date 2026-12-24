using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Translumo.Configuration;
using Translumo.Services;

namespace Translumo.MVVM.Views
{
    public partial class OcrOutputWindow : Window
    {
        private const uint ExcludeFromCapture = 0x11;
        private readonly ChatUITextMediator _mediator;

        [DllImport("user32.dll")]
        private static extern bool SetWindowDisplayAffinity(IntPtr window, uint affinity);

        public OcrOutputWindow(ChatUITextMediator mediator, ChatWindowConfiguration configuration)
        {
            InitializeComponent();
            DataContext = configuration;
            _mediator = mediator;
            _mediator.OcrTextRaised += OnOcrTextRaised;

            var workArea = SystemParameters.WorkArea;
            Left = Math.Max(workArea.Left, workArea.Right - Width - 20);
            Top = workArea.Top + 20;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            SetWindowDisplayAffinity(new WindowInteropHelper(this).Handle, ExcludeFromCapture);
        }

        protected override void OnClosed(EventArgs e)
        {
            _mediator.OcrTextRaised -= OnOcrTextRaised;
            base.OnClosed(e);
        }

        private void OnOcrTextRaised(object sender, string text)
        {
            Output.Text = string.IsNullOrWhiteSpace(text) ? "No text recognized." : text;
            Output.ScrollToHome();
        }

        private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            DragMove();
        }
    }
}
