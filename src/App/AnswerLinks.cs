using System.Collections.Generic;
using System.Linq;

// Finds which phrase on the screen every translation on the page belongs to.
class AnswerLinks
{
    // The number of an answer and what it was asked about.
    readonly Dictionary<string, List<Phrase>> questions = new Dictionary<string, List<Phrase>>();

    public List<WordLink> Match(List<AnswerTitle> titles, List<Phrase> lastQuestion)
    {
        var links = new List<WordLink>();
        foreach (var answer in titles.GroupBy(x => x.AnswerId))
        {
            List<Phrase> phrases;
            if (!questions.TryGetValue(answer.Key, out phrases))
            {
                if (answer.First().IsOld)
                {
                    continue;
                }
                phrases = questions[answer.Key] = lastQuestion;
            }
            links.AddRange(MatchAnswer(answer.ToList(), phrases));
        }
        return links;
    }

    // By the English word, and if it is written differently, by the order.
    static IEnumerable<WordLink> MatchAnswer(List<AnswerTitle> titles, List<Phrase> phrases)
    {
        var free = new List<Phrase>(phrases);
        foreach (AnswerTitle title in titles)
        {
            Phrase phrase = free.FirstOrDefault(x => x.IsTranslatedAs(title.Word));
            bool canUseOrder = titles.Count <= phrases.Count && title.Index < phrases.Count;
            if (phrase == null && canUseOrder && free.Contains(phrases[title.Index]))
            {
                phrase = phrases[title.Index];
            }
            if (phrase != null)
            {
                free.Remove(phrase);
                yield return new WordLink { Words = phrase.Rows, TranslationY = title.Y };
            }
        }
    }
}
