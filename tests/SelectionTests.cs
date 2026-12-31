using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

// Choosing words must never lose or repeat anything.
static class SelectionTests
{
    static WordSelection selection;

    static int Main()
    {
        ClicksAddAndRemove();
        FramesAddAndRemove();
        FramesWithoutWordsStay();
        HalfReadFramesGoAsPictures();
        AskedWordsAreNotRepeated();
        return 0;
    }

    static void ClicksAddAndRemove()
    {
        Start();
        Click("gone");
        Click("off");
        Expect("clicks add", "gone off");
        selection.Click(new Point(900, 900));
        Expect("an empty place changes nothing", "gone off");
        Click("gone");
        Expect("a second click removes one word", "off");
    }

    static void FramesAddAndRemove()
    {
        Start();
        Click("grid");
        Rectangle firstLine = new Rectangle(0, 0, 170, 40);
        selection.ChooseInside(firstLine);
        Expect("a frame adds to the choice", "grid gone off");
        selection.ChooseInside(firstLine);
        Expect("the same frame takes its words away", "grid");
    }

    static void FramesWithoutWordsStay()
    {
        Start();
        Click("grid");
        selection.ChooseInside(new Rectangle(500, 500, 80, 60));
        Expect("a frame does not disturb words", "grid");
        Check("a frame is kept", selection.Frames.Count == 1);
        selection.Click(new Point(520, 520));
        Check("a click removes the frame", selection.Frames.Count == 0);
        Expect("and leaves the words", "grid");
    }

    static void HalfReadFramesGoAsPictures()
    {
        Start();
        Click("off");
        Click("grid");
        selection.ChooseInside(new Rectangle(100, 5, 300, 40));
        Expect("a word inside a half-read frame is not asked twice", "grid");
        Check("the frame goes as a picture", selection.Frames.Count == 1);
    }

    static void AskedWordsAreNotRepeated()
    {
        Start();
        Click("gone");
        Click("off");
        List<Word> asked = selection.Chosen.ToList();
        Click("grid");
        selection.MarkAsked(asked, new List<Rectangle>());
        Expect("only new words are left", "grid");
        Check("asked words stay visible", selection.HasAsked && selection.AskedHighlights().Any());
    }

    static void Start()
    {
        selection = new WordSelection();
        selection.All.Add(new Word { Text = "gone", Box = new Rectangle(10, 10, 80, 20), Line = 1 });
        selection.All.Add(new Word { Text = "off", Box = new Rectangle(110, 10, 50, 20), Line = 1 });
        selection.All.Add(new Word { Text = "grid", Box = new Rectangle(10, 80, 70, 20), Line = 2 });
    }

    static void Click(string text)
    {
        Rectangle box = selection.All.First(x => x.Text == text).Box;
        selection.Click(new Point(box.X + box.Width / 2, box.Y + box.Height / 2));
    }

    static void Expect(string label, string words)
    {
        Check(label, string.Join(" ", selection.Chosen.Select(x => x.Text)) == words);
    }

    static void Check(string label, bool isRight)
    {
        Console.WriteLine(label + " " + isRight);
        if (!isRight)
        {
            throw new Exception(label);
        }
    }
}
