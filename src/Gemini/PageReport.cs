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
    // The phrase under the mouse, or 0.
    public int Number { get; set; }
    // The English words that the answers are about.
    public List<string> Words { get; set; }
}
