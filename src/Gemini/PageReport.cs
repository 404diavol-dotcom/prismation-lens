using System.Collections.Generic;

// What the page tells the program, see page.js.
class PageReport
{
    public string Type { get; set; }
    public int Question { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public bool Pressed { get; set; }
    public string Reason { get; set; }
    public bool HasImage { get; set; }
    public int Height { get; set; }
    public bool IsWritten { get; set; }
    public List<AnswerTitle> Titles { get; set; }
}

// A translation on the page: the line from the word on the screen ends here.
class AnswerTitle
{
    public string AnswerId { get; set; }
    public string Word { get; set; }
    public int Index { get; set; }
    public float Y { get; set; }
}
