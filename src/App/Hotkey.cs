using System;
using System.Windows.Forms;

// A key combination such as "Alt+`".
class Hotkey
{
    public const uint Alt = 1;
    public const uint Ctrl = 2;
    public const uint Shift = 4;

    public uint Modifiers { get; private set; }
    public Keys Key { get; private set; }

    public bool HasModifiers { get { return Modifiers != 0; } }

    // Returns null if the text is not a combination, for example "none".
    public static Hotkey Parse(string text)
    {
        var hotkey = new Hotkey();
        foreach (string part in text.Split('+'))
        {
            string name = part.Trim().ToLowerInvariant();
            switch (name)
            {
                case "alt":
                    hotkey.Modifiers |= Alt;
                    break;
                case "ctrl":
                    hotkey.Modifiers |= Ctrl;
                    break;
                case "shift":
                    hotkey.Modifiers |= Shift;
                    break;
                case "`":
                    hotkey.Key = Keyboard.TildeKey;
                    break;
                case "\\":
                    hotkey.Key = Keys.Oem5;
                    break;
                default:
                    Keys key;
                    if (name != "none" && Enum.TryParse(name, true, out key))
                    {
                        hotkey.Key = key;
                    }
                    break;
            }
        }
        return hotkey.Key == Keys.None ? null : hotkey;
    }

    public static string ToText(Keys pressed)
    {
        Keys key = pressed & Keys.KeyCode;
        string name = key == Keys.Oem5 ? "\\" : key == Keys.Oemtilde ? "`" : key.ToString();
        return ((pressed & Keys.Control) != 0 ? "Ctrl+" : "")
            + ((pressed & Keys.Alt) != 0 ? "Alt+" : "")
            + ((pressed & Keys.Shift) != 0 ? "Shift+" : "")
            + name;
    }
}
