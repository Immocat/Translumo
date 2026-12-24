using System.Windows.Input;

namespace Translumo.HotKeys
{
    public class HotKeyInfo
    {
        public Key Key { get; set; }

        public KeyModifier KeyModifier { get; set; }

        public HotKeyInfo(Key key, KeyModifier keyModifier)
        {
            Key = key;
            KeyModifier = keyModifier;
        }

        public HotKeyInfo()
        {
        }

        public override bool Equals(object obj)
        {
            var anotherHotKey = obj as HotKeyInfo;
            if (anotherHotKey == null)
            {
                return false;
            }

            return this.Key == anotherHotKey.Key && this.KeyModifier == anotherHotKey.KeyModifier;
        }

        public override string ToString()
        {
            return Format(Key, KeyModifier);
        }

        internal static string Format(Key key, KeyModifier modifier)
        {
            return ((modifier & KeyModifier.Ctrl) != 0 ? "Ctrl+" : "")
                + ((modifier & KeyModifier.Alt) != 0 ? "Alt+" : "")
                + ((modifier & KeyModifier.Shift) != 0 ? "Shift+" : "")
                + ((modifier & KeyModifier.Win) != 0 ? "Win+" : "")
                + (key == Key.Oem3 ? "~" : key.ToString());
        }
    }
}
