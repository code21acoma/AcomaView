using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Input;

namespace AcomaView.Views;

// Na národních rozloženích klávesnice (např. české) nemusí fyzická klávesa "+"/"-" odpovídat
// Key.OemPlus/OemMinus - Windows přiřazuje virtuální kódy číselné řady podle pozice na klávesnici
// (US layout), ne podle skutečně vytištěného znaku. ToUnicode zjistí, jaký znak klávesa doopravdy
// vytiskne v aktuálním rozložení, bez ohledu na to, jaký Key enum WPF nahlásí.
internal static class KeyboardLayoutHelper
{
    // Klávesy, které na nějakém běžném rozložení klávesnice mohou vytisknout "+" nebo "-" -
    // omezuje se na tuto malou skupinu, aby se ToUnicode nevolal pro každé stisknutí klávesy
    // (mohlo by to narušit stav složených/mrtvých kláves u diakritiky).
    private static readonly Key[] PlusMinusCandidateKeys =
    [
        Key.Add, Key.Subtract, Key.OemPlus, Key.OemMinus,
        Key.D0, Key.D1, Key.D2, Key.D3, Key.D4, Key.D5, Key.D6, Key.D7, Key.D8, Key.D9
    ];

    public static bool IsPlusMinusKey(Key key, char expected) =>
        Array.IndexOf(PlusMinusCandidateKeys, key) >= 0 && ProducesCharacter(key, expected);

    private static bool ProducesCharacter(Key key, char expected)
    {
        var virtualKey = (uint)KeyInterop.VirtualKeyFromKey(key);
        var scanCode = NativeMethods.MapVirtualKey(virtualKey, 0);

        foreach (var shiftDown in new[] { false, true })
        {
            var keyboardState = new byte[256];
            if (shiftDown)
                keyboardState[0x10] = 0x80;

            var buffer = new StringBuilder(8);
            var result = NativeMethods.ToUnicode(virtualKey, scanCode, keyboardState, buffer, buffer.Capacity, 0);
            if (result > 0 && buffer.Length > 0 && buffer[0] == expected)
                return true;
        }

        return false;
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll")]
        public static extern int ToUnicode(uint virtualKey, uint scanCode, byte[] keyboardState,
            StringBuilder receivingBuffer, int bufferSize, uint flags);

        [DllImport("user32.dll")]
        public static extern uint MapVirtualKey(uint code, uint mapType);
    }
}
