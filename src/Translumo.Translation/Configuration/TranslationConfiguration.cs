using Translumo.Infrastructure.Language;
using Translumo.Translation.AiTutor;
using Translumo.Utils;

namespace Translumo.Translation.Configuration
{
    public class TranslationConfiguration : BindableBase
    {
        public static TranslationConfiguration Default => new TranslationConfiguration()
        {
            TranslateFromLang = Languages.English,
            TranslateToLang = Languages.Russian,
            Translator = Translators.Google,
            DeeplApiKey = string.Empty,
            YandexApiKey = string.Empty
        };

        public Languages TranslateFromLang
        {
            get => _translateFromLang;
            set
            {
                SetProperty(ref _translateFromLang, value);
            }
        }

        public Languages[] OcrSourceLanguages
        {
            get => _ocrSourceLanguages;
            set => SetProperty(ref _ocrSourceLanguages, value);
        }

        public Languages[] GetOcrSourceLanguages()
        {
            return _ocrSourceLanguages is { Length: > 0 } ? _ocrSourceLanguages : [TranslateFromLang];
        }

        public bool UseAiTutorForOneShot
        {
            get => _useAiTutorForOneShot;
            set => SetProperty(ref _useAiTutorForOneShot, value);
        }

        public bool UseAiTutorForContinuousCapture
        {
            get => _useAiTutorForContinuousCapture;
            set => SetProperty(ref _useAiTutorForContinuousCapture, value);
        }

        public Languages[] AutomaticTutorTargetLanguages
        {
            get => _automaticTutorTargetLanguages;
            set => SetProperty(ref _automaticTutorTargetLanguages, value ?? []);
        }

        public AiTutorModel TutorModel
        {
            get => _tutorModel;
            set => SetProperty(ref _tutorModel, value);
        }

        public Languages TranslateToLang
        {
            get => _translateToLang;
            set
            {
                SetProperty(ref _translateToLang, value);
            }
        }

        public Translators Translator
        {
            get => _translator;
            set
            {
                SetProperty(ref _translator, value);
            }
        }

        public string DeeplApiKey
        {
            get => _deeplApiKey;
            set
            {
                SetProperty(ref _deeplApiKey, value);
            }
        }

        public string YandexApiKey
        {
            get => _yandexApiKey;
            set
            {
                SetProperty(ref _yandexApiKey, value);
            }
        }


        private Languages _translateFromLang;
        private Languages[] _ocrSourceLanguages;
        private bool _useAiTutorForOneShot;
        private bool _useAiTutorForContinuousCapture;
        private Languages[] _automaticTutorTargetLanguages = [Languages.Japanese, Languages.French, Languages.Spanish];
        private AiTutorModel _tutorModel = AiTutorModel.MiniMaxMPlan;
        private Languages _translateToLang;
        private Translators _translator;
        private string _deeplApiKey = string.Empty;
        private string _yandexApiKey = string.Empty;
    }
}
