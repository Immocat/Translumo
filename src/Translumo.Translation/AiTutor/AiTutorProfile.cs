using System;
using System.IO;

namespace Translumo.Translation.AiTutor
{
    public sealed record AiTutorProfile(Uri Endpoint, string Model, string KeyFile)
    {
        public static AiTutorProfile Load()
        {
            var url = Environment.GetEnvironmentVariable("TRANSLUMO_TUTOR_BASE_URL")?.Trim();
            var model = Environment.GetEnvironmentVariable("TRANSLUMO_TUTOR_MODEL")?.Trim();
            var keyFile = Environment.GetEnvironmentVariable("TRANSLUMO_TUTOR_KEY_FILE")?.Trim();

            if (string.IsNullOrWhiteSpace(model) || string.IsNullOrWhiteSpace(keyFile) || string.IsNullOrWhiteSpace(url))
            {
                throw new AiTutorException("AI Tutor needs an API base URL, model, and local key file. See the AI tutor handoff.");
            }

            if (!Uri.TryCreate(url, UriKind.Absolute, out var baseUri) ||
                (baseUri.Scheme != Uri.UriSchemeHttps && !(baseUri.IsLoopback && baseUri.Scheme == Uri.UriSchemeHttp)) ||
                !string.IsNullOrEmpty(baseUri.UserInfo) || !string.IsNullOrEmpty(baseUri.Query) ||
                !string.IsNullOrEmpty(baseUri.Fragment))
            {
                throw new AiTutorException("Use an HTTPS API base URL without credentials or parameters. HTTP is available for local tests.");
            }

            if (!Path.IsPathFullyQualified(keyFile))
            {
                throw new AiTutorException("TRANSLUMO_TUTOR_KEY_FILE must be an absolute path.");
            }

            return new AiTutorProfile(new Uri(url.TrimEnd('/') + "/chat/completions"), model, keyFile);
        }
    }

    public sealed class AiTutorException(string message) : Exception(message);
}
