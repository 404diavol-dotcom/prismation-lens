using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

// Asks the English dictionary built into Windows. It only helps to choose the best reading.
static class SpellChecker
{
    const int CacheLimit = 20000;

    static readonly Dictionary<string, bool> Known = new Dictionary<string, bool>();
    static readonly Lazy<IChecker> Checker = new Lazy<IChecker>(CreateChecker);

    public static bool IsWord(string word)
    {
        lock (Known)
        {
            bool result;
            if (Known.TryGetValue(word, out result))
            {
                return result;
            }

            if (Known.Count > CacheLimit)
            {
                Known.Clear();
            }
            result = Ask(word);
            Known[word] = result;
            return result;
        }
    }

    static bool Ask(string word)
    {
        if (Checker.Value == null)
        {
            return word.All(char.IsLetter);
        }
        try
        {
            var errors = Checker.Value.Check(word);
            try
            {
                IntPtr error;
                bool hasNoErrors = errors.Next(out error) != 0;
                if (error != IntPtr.Zero) Marshal.Release(error);
                return hasNoErrors;
            }
            finally { Marshal.ReleaseComObject(errors); }
        }
        catch (Exception)
        {
            return false;
        }
    }

    static IChecker CreateChecker()
    {
        try
        {
            return ((IFactory)new FactoryClass()).Create("en-US");
        }
        catch (Exception e)
        {
            Log.Write("dictionary: " + e.Message);
            return null;
        }
    }

    // Parts of the Windows Spell Checking API. The order of the methods matters.

    [ComImport, Guid("7AB36653-1796-484B-BDFA-E74F1DB7C1DC")]
    class FactoryClass
    {
    }

    [ComImport, Guid("8E018A9D-2415-4677-BF08-794EA61F94BB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFactory
    {
        IntPtr GetLanguages();
        int IsSupported([MarshalAs(UnmanagedType.LPWStr)] string language);
        IChecker Create([MarshalAs(UnmanagedType.LPWStr)] string language);
    }

    [ComImport, Guid("B6FD0B71-E2BC-4653-8D05-F197E412770B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IChecker
    {
        IntPtr GetLanguage();
        IErrors Check([MarshalAs(UnmanagedType.LPWStr)] string text);
    }

    [ComImport, Guid("803E3BD4-2828-4410-8290-418D1D73C762"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IErrors
    {
        [PreserveSig]
        int Next(out IntPtr error);
    }
}
