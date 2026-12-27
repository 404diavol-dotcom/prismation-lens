using System;

// Chooses the height of the page for an answer: large steps while it is being written, an exact fit at the end.
class AnswerHeight
{
    const int Step = 100;
    const int SpareWhileWriting = 40;
    const int NoticeableExtra = 90;

    int tallest;

    // Returns the current height if nothing has to change.
    public int Choose(int content, bool isWritten, int current)
    {
        tallest = Math.Max(tallest, RoundUp(content + SpareWhileWriting));
        bool isTooTall = isWritten && current - content > NoticeableExtra;
        if (content <= current && !isTooTall)
        {
            return current;
        }
        return isWritten ? content : tallest;
    }

    static int RoundUp(int value)
    {
        return (value + Step - 1) / Step * Step;
    }
}
