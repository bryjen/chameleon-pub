/// The tokenizer (`engine/nlp/tokenizer.ts`) and the few places where .NET has to be told to behave like JavaScript.
module Ats.Text

open System.Text.RegularExpressions

/// JavaScript's `Math.round`: halves go up. `Math.Round` would send them to the even number.
let jsRound (value: float) : int =
    let below = floor value
    int (if value - below >= 0.5 then below + 1.0 else below)

/// What JavaScript's `\s` matches, for use inside a character class.
[<Literal>]
let jsSpace = @"\t\n\x0B\f\r \u00A0\u1680\u2000-\u200A\u2028\u2029\u202F\u205F\u3000\uFEFF"

/// JavaScript's `toLowerCase`, which also splits the dotted capital I in two.
let jsLower (text: string) : string =
    text.Replace("\u0130", "i\u0307").ToLowerInvariant()

// english words that carry no meaning for keyword matching
let stopWords : Set<string> =
    set
        [ "a"; "an"; "the"; "and"; "or"; "but"; "in"; "on"; "at"; "to"; "for"; "of"; "with"; "by"; "from"; "as"
          "is"; "was"; "are"; "were"; "be"; "been"; "being"; "have"; "has"; "had"; "do"; "does"; "did"; "will"
          "would"; "could"; "should"; "may"; "might"; "shall"; "can"; "need"; "not"; "no"; "nor"; "so"; "if"
          "then"; "than"; "too"; "very"; "just"; "about"; "above"; "after"; "again"; "all"; "also"; "am"; "any"
          "because"; "before"; "between"; "both"; "each"; "few"; "further"; "get"; "got"; "here"; "how"; "i"
          "into"; "it"; "its"; "me"; "more"; "most"; "my"; "myself"; "now"; "only"; "other"; "our"; "out"; "over"
          "own"; "same"; "she"; "he"; "her"; "him"; "his"; "some"; "such"; "that"; "their"; "them"; "there"
          "these"; "they"; "this"; "those"; "through"; "under"; "until"; "up"; "us"; "we"; "what"; "when"
          "where"; "which"; "while"; "who"; "whom"; "why"; "you"; "your"; "etc"; "ie"; "eg"; "per"; "via" ]

let private separators = Regex($"[{jsSpace},;|]+")

// leading and trailing punctuation goes; `#` and `+` stay, as in C# and C++
let private edges = Regex(@"^[^a-zA-Z0-9#+]+|[^a-zA-Z0-9#+]+\z")

/// The terms of a text: lowercased, punctuation trimmed, stop words and single characters dropped. Duplicates stay.
let tokenize (text: string) : string list =
    [ for word in separators.Split text do
        let cleaned = edges.Replace(word, "")
        if cleaned.Length > 0 then
            let normalized = jsLower cleaned
            if not (stopWords.Contains normalized) && normalized.Length >= 2 then
                yield normalized ]

// JavaScript's `trim` takes off the same characters its `\s` matches, which is not .NET's idea of white space.
let private trimmed : char[] =
    let space = Regex($"[{jsSpace}]")
    [| for code in 0 .. 0xFFFF do
        if space.IsMatch(string (char code)) then yield char code |]

/// JavaScript's `trim`.
let jsTrim (text: string) : string =
    text.Trim(trimmed)

/// JavaScript's `\b` before and after a word: only ASCII letters, digits and `_` are word characters.
[<Literal>]
let wordStart = "(?<![A-Za-z0-9_])"

[<Literal>]
let wordEnd = "(?![A-Za-z0-9_])"

/// JavaScript's `trimStart`.
let jsTrimStart (text: string) : string =
    text.TrimStart(trimmed)
