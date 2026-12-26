// The interface speaks Russian or English.
static class Language
{
    public static bool IsEnglish;

    public static string Pick(string russian, string english)
    {
        return IsEnglish ? english : russian;
    }
}
