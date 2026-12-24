using Translumo.Utils;

namespace Translumo.MVVM.Models
{
    public sealed class OcrLanguageOption(DisplayLanguage language, bool selected) : BindableBase
    {
        private bool _isSelected = selected;
        private bool _canToggle = true;

        public DisplayLanguage Language { get; } = language;

        public bool IsSelected
        {
            get => _isSelected;
            set => SetProperty(ref _isSelected, value);
        }

        public bool CanToggle
        {
            get => _canToggle;
            set => SetProperty(ref _canToggle, value);
        }
    }
}
