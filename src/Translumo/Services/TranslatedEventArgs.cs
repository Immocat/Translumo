using System;
using Translumo.Infrastructure;

namespace Translumo.Services
{
    public class TranslatedEventArgs : EventArgs
    {
        public string Text { get; set; }
        public TextTypes TextType { get; set; }
        public string Footer { get; }

        public TranslatedEventArgs(string text, TextTypes textType, string footer = null)
        {
            Text = text;
            TextType = textType;
            Footer = footer;
        }
    }
}
