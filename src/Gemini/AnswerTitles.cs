using System;
using System.Collections.Generic;
using System.Windows.Automation;

// A translation on the page: the line from the word on the screen ends here.
class AnswerTitle
{
    public string AnswerId;
    public string Word = "";
    public bool IsOld;
    public int Index;
    public float Y;
}

class AnswerTitles
{
    public readonly List<AnswerTitle> Titles = new List<AnswerTitle>();
    public bool IsScrollable;
    public double Bottom { get; private set; }

    AutomationElement first;
    double firstTop;

    // A paragraph is a nameless element with text inside, a title carries its own name.
    // The first paragraph after a title is the English word it translates.
    public void Add(string answerId, bool isOld, IEnumerable<AutomationElement> texts, double pageTop, int lineHeight)
    {
        AnswerTitle last = null;
        bool isInsideParagraph = false;
        int index = 0;
        foreach (var text in texts)
        {
            var area = text.Cached.BoundingRectangle;
            string name = (text.Cached.Name ?? "").Trim();
            if (area.IsEmpty)
            {
                continue;
            }

            Bottom = Math.Max(Bottom, area.Bottom);
            if (name == "")
            {
                isInsideParagraph = true;
                continue;
            }

            if (!isInsideParagraph && (last == null || last.Word != ""))
            {
                double middle = area.Top - pageTop + Math.Min(area.Height, lineHeight) / 2;
                last = new AnswerTitle { AnswerId = answerId, IsOld = isOld, Index = index++, Y = (float)middle };
                Titles.Add(last);
                RememberFirst(text, area.Top);
            }
            else if (last != null && last.Word == "")
            {
                last.Word = name;
            }
            isInsideParagraph = false;
        }
    }

    // Asking for the place of one element costs almost nothing.
    public bool HasScrolled()
    {
        if (!IsScrollable || first == null)
        {
            return false;
        }
        try
        {
            return Math.Abs(first.Current.BoundingRectangle.Top - firstTop) > 1;
        }
        catch (Exception)
        {
            first = null;
            return false;
        }
    }

    void RememberFirst(AutomationElement title, double top)
    {
        if (first == null)
        {
            first = title;
            firstTop = top;
        }
    }
}
