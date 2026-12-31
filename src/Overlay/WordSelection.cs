using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

// The recognised words, the ones the user has chosen, and the ones already translated on this frame.
class WordSelection
{
    const int SmallestFrame = 12;

    public List<Word> All = new List<Word>();
    public readonly List<Word> Chosen = new List<Word>();

    // Frames drawn by hand around text that was not recognised.
    public readonly List<Rectangle> Frames = new List<Rectangle>();

    // What the open card has already been asked about. It is not asked again.
    readonly List<Word> asked = new List<Word>();
    readonly List<Rectangle> askedFrames = new List<Rectangle>();

    public bool IsEmpty { get { return Chosen.Count == 0 && Frames.Count == 0; } }

    public bool HasAsked { get { return asked.Count > 0 || askedFrames.Count > 0; } }

    public Rectangle Area { get { return Boxes.Around(Chosen.Select(x => x.Box).Concat(Frames)); } }

    // Everything that should stay visible beside the card.
    public IEnumerable<Rectangle> Important
    {
        get { return Chosen.Concat(asked).Select(x => x.Box).Concat(Frames).Concat(askedFrames); }
    }

    // ----- finding -----

    public Word At(Point point)
    {
        return All
            .Where(x => Rectangle.Inflate(x.Box, 5, 5).Contains(point))
            .OrderBy(x => Boxes.Distance(x.Box, point))
            .FirstOrDefault();
    }

    // ----- choosing: every action adds to the choice or takes away its own part, never the rest -----

    // Returns false if there is nothing under the pointer.
    public bool Click(Point point)
    {
        if (Frames.RemoveAll(x => x.Contains(point)) > 0)
        {
            return true;
        }
        Word word = At(point);
        if (word == null)
        {
            return false;
        }
        if (!Chosen.Remove(word))
        {
            Chosen.Add(word);
        }
        return true;
    }

    // A frame adds the words inside it. If all of them are already chosen, it takes them away.
    // If a good part of it was not recognised, Gemini reads the whole frame from the picture.
    public void ChooseInside(Rectangle frame)
    {
        List<Word> inside = Inside(frame);
        if (HasUnreadText(frame, inside))
        {
            Chosen.RemoveAll(inside.Contains);
            if (frame.Width >= SmallestFrame && frame.Height >= SmallestFrame)
            {
                Frames.Add(frame);
            }
        }
        else if (inside.All(Chosen.Contains))
        {
            Chosen.RemoveAll(inside.Contains);
        }
        else
        {
            Chosen.AddRange(inside.Except(Chosen).ToList());
        }
    }

    static bool HasUnreadText(Rectangle frame, List<Word> inside)
    {
        if (inside.Count == 0)
        {
            return true;
        }
        Rectangle read = Boxes.Around(inside.Select(x => x.Box));
        return read.Width * 2 < frame.Width || read.Height * 3 < frame.Height;
    }

    // A neighbour that the frame has only touched does not count.
    public List<Word> Inside(Rectangle frame)
    {
        return All.Where(x => IsMostlyInside(x.Box, frame)).ToList();
    }

    static bool IsMostlyInside(Rectangle box, Rectangle frame)
    {
        Rectangle shared = Rectangle.Intersect(box, frame);
        return shared.Width * 2 > box.Width && shared.Height * 5 > box.Height * 2;
    }

    // ----- asking -----

    // These have gone to Gemini. Anything chosen after them stays chosen.
    public void MarkAsked(List<Word> words, List<Rectangle> frames)
    {
        asked.AddRange(words.Except(asked).ToList());
        askedFrames.AddRange(frames.Except(askedFrames).ToList());
        Chosen.RemoveAll(words.Contains);
        Frames.RemoveAll(frames.Contains);
    }

    // ----- showing -----

    public bool IsMarked(Word word)
    {
        return Chosen.Contains(word) || asked.Contains(word);
    }

    public IEnumerable<Rectangle> Highlights()
    {
        return RowsOf(Chosen).Concat(Frames);
    }

    public IEnumerable<Rectangle> AskedHighlights()
    {
        return RowsOf(asked).Concat(askedFrames);
    }

    // Neighbours in a line get one highlight instead of many small ones.
    IEnumerable<Rectangle> RowsOf(List<Word> words)
    {
        foreach (var line in words.GroupBy(x => x.Line))
        {
            Rectangle joined = Rectangle.Empty;
            foreach (Word word in All.Where(x => x.Line == line.Key).OrderBy(x => x.Box.X))
            {
                if (line.Contains(word))
                {
                    joined = joined.IsEmpty ? word.Box : Rectangle.Union(joined, word.Box);
                }
                else if (!joined.IsEmpty)
                {
                    yield return joined;
                    joined = Rectangle.Empty;
                }
            }
            if (!joined.IsEmpty)
            {
                yield return joined;
            }
        }
    }
}
