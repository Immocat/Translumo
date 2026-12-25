using System;
using Translumo.Infrastructure;

namespace Translumo.MVVM.Models
{
    public class ChatItemAddedEventArgs : EventArgs
    {
        public string Text { get; set; }

        public TextTypes TextType { get; set; }
        public string Footer { get; }

        public ChatItemAddedEventArgs(string text, TextTypes textType, string footer = null)
        {
            this.Text = text;
            this.TextType = textType;
            Footer = footer;
        }
    }
}
