using System.Windows.Input;

using Translumo.HotKeys;

namespace Translumo.MVVM.Common
{
    public struct KeyCombination
    {
        public Key Key;
        public ModifierKeys Modifier;

        public override string ToString()
        {
            return HotKeyInfo.Format(Key, (KeyModifier)Modifier);
        }
    }
}
