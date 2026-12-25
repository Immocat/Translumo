using System;
using System.IO;

namespace Translumo.Translation.AiTutor
{
    public sealed record AiTutorProfile(Uri Endpoint, string Model, string KeyFile,
        AiTutorModel Choice = AiTutorModel.MiniMaxMPlan)
    {
        private const string DeepSeekBaseUrl = "https://api.deepseek.com";

        public static AiTutorProfile Load(AiTutorModel choice)
        {
            return choice switch
            {
                AiTutorModel.MiniMaxMPlan => LoadMiniMax(),
                AiTutorModel.DeepSeekFlash => LoadDeepSeek(),
                _ => throw new AiTutorException("Select a supported AI Tutor model in Settings.")
            };
        }

        private static AiTutorProfile LoadMiniMax()
        {
            var url = ReadSetting("TRANSLUMO_TUTOR_BASE_URL");
            var model = ReadSetting("TRANSLUMO_TUTOR_MODEL");
            var keyFile = ReadSetting("TRANSLUMO_TUTOR_KEY_FILE");
            if (string.IsNullOrWhiteSpace(model) || string.IsNullOrWhiteSpace(keyFile) || string.IsNullOrWhiteSpace(url))
            {
                throw new AiTutorException("MiniMax needs an API base URL, model, and local key file. See the AI tutor handoff.");
            }

            return Create(url, model, keyFile, "TRANSLUMO_TUTOR_KEY_FILE", AiTutorModel.MiniMaxMPlan);
        }

        private static AiTutorProfile LoadDeepSeek()
        {
            const string keySetting = "TRANSLUMO_DEEPSEEK_KEY_FILE";
            var keyFile = ReadSetting(keySetting);
            if (string.IsNullOrWhiteSpace(keyFile))
            {
                throw new AiTutorException("DeepSeek Flash needs a DeepSeek API key. Set TRANSLUMO_DEEPSEEK_KEY_FILE and relaunch Translumo.");
            }

            return Create(DeepSeekBaseUrl, "deepseek-flash", keyFile, keySetting, AiTutorModel.DeepSeekFlash);
        }

        private static AiTutorProfile Create(string url, string model, string keyFile, string keySetting,
            AiTutorModel choice)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var baseUri) ||
                (baseUri.Scheme != Uri.UriSchemeHttps && !(baseUri.IsLoopback && baseUri.Scheme == Uri.UriSchemeHttp)) ||
                !string.IsNullOrEmpty(baseUri.UserInfo) || !string.IsNullOrEmpty(baseUri.Query) ||
                !string.IsNullOrEmpty(baseUri.Fragment))
            {
                throw new AiTutorException("Use an HTTPS API base URL without credentials or parameters. HTTP is available for local tests.");
            }

            if (!Path.IsPathFullyQualified(keyFile))
            {
                throw new AiTutorException($"{keySetting} must be an absolute path.");
            }

            return new AiTutorProfile(new Uri(url.TrimEnd('/') + "/chat/completions"), model, keyFile, choice);
        }

        private static string ReadSetting(string name) => Environment.GetEnvironmentVariable(name)?.Trim();
    }

    public sealed class AiTutorException(string message, bool retryable = false, bool blocksProvider = false,
        TimeSpan? retryAfter = null) : Exception(message)
    {
        public bool Retryable { get; } = retryable;
        public bool BlocksProvider { get; } = blocksProvider;
        public TimeSpan? RetryAfter { get; } = retryAfter;
    }
}
