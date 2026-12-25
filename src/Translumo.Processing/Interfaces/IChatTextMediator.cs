using Translumo.Infrastructure;

namespace Translumo.Processing.Interfaces
{
    public interface IChatTextMediator
    {
        void SendText(string text, bool successful);

        void SendText(string text, TextTypes textType);

        void ClearTexts();

        void SendOcrText(string text);

        void SendTutorReply(string markdown, string footer);

        void UpdateTutorReply(TutorReplyUpdate update);

        // New: send original + translated
        void SendText(string original, string translated);
    }

    public sealed record TutorReplyUpdate(System.Guid Id, string Markdown, bool IsFirst, string Footer = null);
}
