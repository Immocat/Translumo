using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using Translumo.Configuration;
using Translumo.Infrastructure;
using Translumo.MVVM.Models;
using Translumo.MVVM.ViewModels;
using Translumo.Processing.Interfaces;
using Translumo.Utils;

namespace Translumo.MVVM.Views
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class ChatWindowView : Window
    {
        [DllImport("user32.dll")]
        private static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);

        private const uint WDA_EXCLUDEFROMCAPTURE = 0x11;

        private const double MinSavedWindowWidth = 200;
        private const double MinSavedWindowHeight = 100;
        private const double MinVisibleWindowWidth = 80;
        private const double MinVisibleWindowHeight = 40;

        private Guid _tutorReplyId;
        private Section _tutorReplySection;
        private bool _geometryRestored;

        public ChatWindowView()
        {
            InitializeComponent();
        }

        private void ModelOnChatFirstItemsRemoved(object sender, ChatFirstItemsRemovedEventArgs e)
        {
            RemoveFirstTextBlocks(e.NumberRemoved);
        }

        private void ModelOnChatItemAdded(object sender, ChatItemAddedEventArgs e)
        {
            AppendTextBlock(e.Text, e.TextType, e.Footer);
        }

        private void ModelOnTutorReplyUpdated(object sender, TutorReplyUpdate e)
        {
            if (!e.IsFirst && (_tutorReplySection == null || _tutorReplyId != e.Id))
            {
                return;
            }

            var blocks = rtbChat.Document.Blocks;
            var next = RenderTutorReply(e.Markdown, e.Footer);
            var followReply = e.IsFirst || ReferenceEquals(blocks.LastBlock, _tutorReplySection);
            if (e.IsFirst)
            {
                _tutorReplyId = e.Id;
                blocks.Add(next);
            }
            else
            {
                blocks.InsertBefore(_tutorReplySection, next);
                blocks.Remove(_tutorReplySection);
            }
            _tutorReplySection = next;

            if (followReply)
            {
                rtbChat.ScrollToEnd();
            }
        }

        private void RemoveFirstTextBlocks(int numberBlocks)
        {
            var blocksCollection = rtbChat.Document.Blocks;
            var toDelete = Math.Min(numberBlocks, blocksCollection.Count);
            for (var i = 0; i < toDelete; i++)
            {
                var first = blocksCollection.FirstBlock;
                if (ReferenceEquals(first, _tutorReplySection))
                {
                    _tutorReplySection = null;
                }
                blocksCollection.Remove(first);
            }
        }

        private void AppendTextBlock(string text, TextTypes textType, string footer)
        {
            if (string.IsNullOrEmpty(text))
                return;

            rtbChat.CaretPosition = rtbChat.CaretPosition.DocumentEnd;

            if (textType == TextTypes.TutorMarkdown)
            {
                rtbChat.Document.Blocks.Add(RenderTutorReply(text, footer));
            }
            else
            {
                var paragraph = new Paragraph { LineHeight = fontTextBlockInstance.LineHeight, TextAlignment = fontTextBlockInstance.TextAlignment};
                var run = GetRunInstance(textType).Clone(text);
                paragraph.Inlines.Add(run);
                rtbChat.Document.Blocks.Add(paragraph);
            }

            rtbChat.ScrollToEnd();
        }

        private Section RenderTutorReply(string text, string footer)
        {
            return MarkdownChatRenderer.Render(text, fontRunInstance, fontTextBlockInstance.LineHeight,
                fontTextBlockInstance.TextAlignment, footer);
        }

        private void rtbChat_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left)
            {
                this.DragMove();
            }
        }

        private void Window_SourceInitialized(object sender, EventArgs e)
        {
            var viewModel = DataContext as ChatWindowViewModel;

            viewModel.Model.ChatItemAdded += ModelOnChatItemAdded;
            viewModel.Model.TutorReplyUpdated += ModelOnTutorReplyUpdated;
            viewModel.Model.ChatFirstItemsRemoved += ModelOnChatFirstItemsRemoved;
            viewModel.Model.Configuration.ExcludeFromCaptueChanged += Configuration_ExcludeFromCaptueChanged;

            ExcludeFromCapture(viewModel.Model.Configuration.ExcludeFromCaptue);
            RestoreGeometry(viewModel.Model.Configuration);

            Loaded += (_, _) => _geometryRestored = true;
            SizeChanged += (_, _) => SaveGeometry();
            LocationChanged += (_, _) => SaveGeometry();
        }

        private void RestoreGeometry(ChatWindowConfiguration config)
        {
            if (!double.IsNaN(config.WindowWidth) && !double.IsNaN(config.WindowHeight) &&
                config.WindowWidth >= MinSavedWindowWidth && config.WindowHeight >= MinSavedWindowHeight &&
                config.WindowWidth <= 10000 && config.WindowHeight <= 10000)
            {
                Width = config.WindowWidth;
                Height = config.WindowHeight;
            }

            if (!double.IsNaN(config.WindowLeft) && !double.IsNaN(config.WindowTop) &&
                IsOnScreen(config.WindowLeft, config.WindowTop, Width, Height))
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = config.WindowLeft;
                Top = config.WindowTop;
            }
        }

        private static bool IsOnScreen(double left, double top, double width, double height)
        {
            var screenLeft = SystemParameters.VirtualScreenLeft;
            var screenTop = SystemParameters.VirtualScreenTop;
            var screenRight = screenLeft + SystemParameters.VirtualScreenWidth;
            var screenBottom = screenTop + SystemParameters.VirtualScreenHeight;
            var visibleWidth = Math.Min(left + width, screenRight) - Math.Max(left, screenLeft);
            var visibleHeight = Math.Min(top + height, screenBottom) - Math.Max(top, screenTop);
            return visibleWidth >= MinVisibleWindowWidth && visibleHeight >= MinVisibleWindowHeight;
        }

        private void SaveGeometry()
        {
            if (!_geometryRestored || WindowState != WindowState.Normal ||
                DataContext is not ChatWindowViewModel viewModel)
            {
                return;
            }

            var config = viewModel.Model.Configuration;
            config.WindowLeft = Left;
            config.WindowTop = Top;
            config.WindowWidth = Width;
            config.WindowHeight = Height;
        }

        private void Configuration_ExcludeFromCaptueChanged(object sender, EventArgs e)
        {
            if (sender is ChatWindowConfiguration config)
            {
                bool exclude = config.ExcludeFromCaptue;
                ExcludeFromCapture(exclude);
            }
        }

        // Delay setting display affinity until window handle is created
        // Exclude ChatWindow to be captured in screenshot
        // Requires build 10.0.19041
        private void ExcludeFromCapture(bool exclude)
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;

            if (exclude)
                SetWindowDisplayAffinity(hwnd, WDA_EXCLUDEFROMCAPTURE);
            else
                SetWindowDisplayAffinity(hwnd, 0); // allow capture
        }

        private Run GetRunInstance(TextTypes textType)
        {
            return textType switch
            {
                TextTypes.Info => fontRunInfoInstance,
                TextTypes.Error => fontRunErrorInstance,
                _ => fontRunInstance,
            };
        }
    }
}
