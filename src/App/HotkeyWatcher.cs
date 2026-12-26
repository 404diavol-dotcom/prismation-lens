using System;
using System.Windows.Forms;

// Takes the hotkeys from Windows only while they are useful, so they keep typing everywhere else.
class HotkeyWatcher
{
    public const int MainId = 1;
    public const int AnywhereId = 2;
    public const int EscapeId = 3;

    // The main key together with Shift, Ctrl or Alt gets the numbers from 11 to 17.
    const int HeldId = 10;
    const uint AllModifiers = Hotkey.Alt | Hotkey.Ctrl | Hotkey.Shift;
    const uint DoNotRepeat = 0x4000;

    readonly IntPtr window;
    readonly ActiveWindow active;
    Hotkey main, anywhere;
    bool isMainOn, areHeldOn;

    public HotkeyWatcher(IntPtr window, ActiveWindow active)
    {
        this.window = window;
        this.active = active;
    }

    public Keys MainKey { get { return main == null ? Keys.None : main.Key; } }
    public Keys AnywhereKey { get { return anywhere == null ? Keys.None : anywhere.Key; } }

    // Returns the combination that another program has already taken, or null.
    public string Apply(Settings settings)
    {
        ReleaseAll();
        main = Hotkey.Parse(settings.Hotkey);
        if (main != null && Register(MainId, main.Modifiers, main.Key))
        {
            // Only a check: the key is taken when a game is active.
            Unregister(MainId);
        }
        else
        {
            main = null;
        }

        // This one works everywhere, so it is always taken.
        anywhere = Hotkey.Parse(settings.HotkeyAnywhere);
        if (anywhere != null && !Register(AnywhereId, anywhere.Modifiers, anywhere.Key))
        {
            anywhere = null;
        }

        bool isAnywhereWanted = settings.HotkeyAnywhere.ToLowerInvariant() != KeyField.NoKey;
        Log.Write("hotkey " + settings.Hotkey + " ok=" + (main != null)
            + "; anywhere " + settings.HotkeyAnywhere + " ok=" + (anywhere != null));
        if (main == null)
        {
            return settings.Hotkey;
        }
        return isAnywhereWanted && anywhere == null ? settings.HotkeyAnywhere : null;
    }

    // The old keys must not work while new ones are being chosen.
    public void ReleaseAll()
    {
        SetHeld(false);
        SetMain(false);
        Unregister(AnywhereId);
    }

    // Called a few times a second. The session is the open translation or null.
    public void Update(TranslationSession session)
    {
        bool isOpen = session != null;
        bool isGame = isOpen ? session.IsGame : active.IsGame;
        bool isWanted = main != null && (isOpen || CanStartMain());

        // In games Shift, Ctrl or Alt are often held, and the key has to work then too.
        bool isHeldWanted = isWanted && !main.HasModifiers && (isGame || (isOpen && areHeldOn));
        SetHeld(isHeldWanted);
        SetMain(isWanted);
    }

    // The key may still be taken for a moment after the user has left the game.
    public bool CanStart(int id)
    {
        return id == AnywhereId || (main != null && CanStartMain());
    }

    // The Russian letter "ё" lives on the tilde key: outside games it must type.
    bool CanStartMain()
    {
        bool isLetter = main.Key == Keyboard.TildeKey && !main.HasModifiers;
        return isLetter ? active.IsGame : active.CanBeFrozen;
    }

    // Esc closes the translation even when the Gemini page has the keyboard.
    public void SetEscape(bool on)
    {
        if (on)
        {
            Register(EscapeId, 0, Keys.Escape);
        }
        else
        {
            Unregister(EscapeId);
        }
    }

    void SetMain(bool on)
    {
        if (on == isMainOn)
        {
            return;
        }
        if (on)
        {
            isMainOn = Register(MainId, main.Modifiers, main.Key);
        }
        else
        {
            Unregister(MainId);
            isMainOn = false;
        }
    }

    void SetHeld(bool on)
    {
        if (on == areHeldOn)
        {
            return;
        }
        areHeldOn = on;
        for (uint modifiers = 1; modifiers <= AllModifiers; modifiers++)
        {
            int id = HeldId + (int)modifiers;
            if (!on)
            {
                Unregister(id);
            }
            else if (!IsAnywhere(modifiers, main.Key))
            {
                Register(id, modifiers, main.Key);
            }
        }
    }

    bool IsAnywhere(uint modifiers, Keys key)
    {
        return anywhere != null && anywhere.Modifiers == modifiers && anywhere.Key == key;
    }

    bool Register(int id, uint modifiers, Keys key)
    {
        return Win32.RegisterHotKey(window, id, modifiers | DoNotRepeat, (uint)key);
    }

    void Unregister(int id)
    {
        Win32.UnregisterHotKey(window, id);
    }
}
