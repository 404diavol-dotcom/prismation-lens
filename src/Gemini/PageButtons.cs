using System.Collections.Generic;
using System.Drawing;
using System.Linq;

// The names of the buttons tell what the page is doing. Gemini is English, but Russian names are understood too.
class PageButtons
{
    readonly List<string> names;

    public PageButtons(IEnumerable<string> names, Rectangle sendArea)
    {
        this.names = names.ToList();
        SendArea = sendArea;
    }

    public static PageButtons None { get { return new PageButtons(new string[0], Rectangle.Empty); } }

    public Rectangle SendArea { get; private set; }

    public int Count { get { return names.Count; } }
    public int Images { get { return names.Count(RemovesImage); } }
    public bool HasImage { get { return names.Any(RemovesImage); } }
    public bool CanSend { get { return names.Any(Sends); } }
    public bool IsAnswering { get { return names.Any(Stops); } }

    public static bool RemovesImage(string name)
    {
        return name.Contains("remove attachment")
            || name.Contains("remove file")
            || (name.Contains("удалить") && (name.Contains("вложен") || name.Contains("файл")));
    }

    public static bool Sends(string name)
    {
        return name.Contains("send message") || name.Contains("отправить");
    }

    public static bool Stops(string name)
    {
        return name.StartsWith("stop") || name.StartsWith("останов");
    }

    public static bool SignsIn(string name)
    {
        return name.Trim() == "sign in" || name.Trim() == "войти";
    }
}
