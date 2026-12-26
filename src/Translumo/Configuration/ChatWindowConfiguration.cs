using System;
using System.Windows;
using System.Windows.Media;
using Translumo.MVVM.Models;
using Translumo.Processing.Configuration;
using Translumo.Utils;

namespace Translumo.Configuration
{
    public class ChatWindowConfiguration : BindableBase
    {
        public event EventHandler ExcludeFromCaptueChanged;

        public Color BackgroundColor
        {
            get => _backgroundColor; 
            set
            {
                SetProperty(ref _backgroundColor, value);
            }
        }

        public Color FontColor
        {
            get => _fontColor;
            set
            {
                SetProperty(ref _fontColor, value);
            }
        }

        public float BackgroundOpacity
        {
            get => _backgroundOpacity;
            set
            {
                SetProperty(ref _backgroundOpacity, value);
            }
        }

        public int FontSize
        {
            get => _fontSize;
            set
            {
                SetProperty(ref _fontSize, value);
            }
        }

        public bool FontBold
        {
            get => _fontBold;
            set
            {
                SetProperty(ref _fontBold, value);
            }
        }

        public bool ExcludeFromCaptue
        {
            get => _excludeFromCaptue;
            set
            {
                SetProperty(ref _excludeFromCaptue, value);
                // Only raise the event if the property actually changed
                ExcludeFromCaptueChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public int LineSpacing
        {
            get => _lineSpacing;
            set
            {
                SetProperty(ref _lineSpacing, value);
            }
        }

        public TextAlignment TextAlignment
        {
            get => _textAlignment;
            set
            {
                SetProperty(ref _textAlignment, value);
            }
        }

        public bool Topmost
        {
            get => _topmost;
            set
            {
                SetProperty(ref _topmost, value);
            }
        }

        public double WindowLeft
        {
            get => _windowLeft;
            set
            {
                SetProperty(ref _windowLeft, value);
            }
        }

        public double WindowTop
        {
            get => _windowTop;
            set
            {
                SetProperty(ref _windowTop, value);
            }
        }

        public double WindowWidth
        {
            get => _windowWidth;
            set
            {
                SetProperty(ref _windowWidth, value);
            }
        }

        public double WindowHeight
        {
            get => _windowHeight;
            set
            {
                SetProperty(ref _windowHeight, value);
            }
        }

        [MapInternal]
        public TextProcessingConfiguration TextProcessing
        {
            get => _textProcessing;
            set
            {
                SetProperty(ref _textProcessing, value);
            }
        }

        public static ChatWindowConfiguration Default => new()
        {
            BackgroundColor = Color.FromRgb(0, 0, 0),
            FontColor = Color.FromRgb(255, 255, 255),
            BackgroundOpacity = 0.65f,
            FontSize = 15,
            FontBold = true,
            ExcludeFromCaptue = true,
            LineSpacing = 14,
            TextAlignment = TextAlignment.Left,
            Topmost = true
        };

        private Color _backgroundColor = Color.FromRgb(0, 0, 0);
        private Color _fontColor = Color.FromRgb(255, 255, 255);
        private float _backgroundOpacity = 0.65f;
        private int _fontSize = 15;
        private bool _fontBold = true;
        private bool _excludeFromCaptue = true;
        private int _lineSpacing = 14;
        private TextProcessingConfiguration _textProcessing = TextProcessingConfiguration.Default;
        private TextAlignment _textAlignment;
        private bool _topmost = true;
        private double _windowLeft = double.NaN;
        private double _windowTop = double.NaN;
        private double _windowWidth = double.NaN;
        private double _windowHeight = double.NaN;
    }
}
