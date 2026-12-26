using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Translumo.Infrastructure.Language;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace Translumo.OCR.WindowsOCR
{
    public sealed class WindowsOcrRecognizer
    {
        private readonly (Languages Language, OcrEngine Engine, bool RemoveSpaces)[] _recognizers;

        public IReadOnlyList<Languages> AvailableLanguages { get; }
        public IReadOnlyList<Languages> MissingLanguages { get; }

        public WindowsOcrRecognizer(IEnumerable<LanguageDescriptor> languages)
        {
            var engines = languages.DistinctBy(language => language.Language).Select(language => (language.Language,
                Engine: OcrEngine.TryCreateFromLanguage(new Language(language.Code)), language.UseSpaceRemover)).ToArray();
            _recognizers = engines.Where(recognizer => recognizer.Engine != null).ToArray();
            AvailableLanguages = _recognizers.Select(recognizer => recognizer.Language).ToArray();
            MissingLanguages = engines.Where(recognizer => recognizer.Engine == null)
                .Select(recognizer => recognizer.Language).ToArray();
        }

        public WindowsOcrLine[] Recognize(byte[] screenshot, CancellationToken cancellationToken = default)
        {
            if (_recognizers.Length == 0)
            {
                return [];
            }

            using var input = new MemoryStream(screenshot);
            using var stream = input.AsRandomAccessStream();
            var decoder = BitmapDecoder.CreateAsync(stream).AsTask(cancellationToken).GetAwaiter().GetResult();
            using var bitmap = decoder.GetSoftwareBitmapAsync().AsTask(cancellationToken).GetAwaiter().GetResult();
            var candidates = new List<WindowsOcrLine>();
            var japaneseOnly = _recognizers.Length == 1 && _recognizers[0].Language == Languages.Japanese;

            foreach (var (language, engine, removeSpaces) in _recognizers)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var result = engine.RecognizeAsync(bitmap).AsTask(cancellationToken).GetAwaiter().GetResult();
                foreach (var line in result.Lines)
                {
                    // Windows OCR separates CJK glyphs with spaces; the legacy recognizer stripped them too.
                    var text = removeSpaces ? line.Text.Replace(" ", string.Empty) : line.Text;
                    if (line.Words.Count == 0 || string.IsNullOrWhiteSpace(text) ||
                        !WindowsOcrLanguageFilter.AcceptRecognizedLine(japaneseOnly, language, text))
                    {
                        continue;
                    }

                    var words = line.Words.Select(word => word.BoundingRect);
                    var bounds = RectangleF.FromLTRB((float)words.Min(word => word.Left),
                        (float)words.Min(word => word.Top), (float)words.Max(word => word.Right),
                        (float)words.Max(word => word.Bottom));
                    candidates.Add(new WindowsOcrLine(language, text, bounds));
                }
            }

            return _recognizers.Length == 1 ? candidates.ToArray() : WindowsOcrLineMerger.Merge(candidates);
        }
    }

    public sealed record WindowsOcrLine(Languages Language, string Text, RectangleF Bounds);
}
