module Chameleon.Server.Pdf.Escape

let public escape (s: string) =
    // The backslash is parked first, so the braces in its replacement are not escaped again.
    s.Replace("\\", "\u0001")
     .Replace("&", "\\&")
     .Replace("%", "\\%")
     .Replace("$", "\\$")
     .Replace("#", "\\#")
     .Replace("_", "\\_")
     .Replace("{", "\\{")
     .Replace("}", "\\}")
     .Replace("~", "\\textasciitilde{}")
     .Replace("^", "\\textasciicircum{}")
     .Replace("\u2019", "'")
     .Replace("\u223C", "$\\sim$")
     .Replace("\u2013", "--")
     .Replace("\u2014", "---")
     .Replace("\u0001", "\\textbackslash{}")

/// A bare link (`example.dev`) gets `https://`; `mailto:` and `tel:` pass through.
let public href (url: string) (label: string) =
    let target =
        if url.StartsWith("http://") || url.StartsWith("https://") || url.StartsWith("mailto:") || url.StartsWith("tel:") then url
        else "https://" + url
    sprintf "\href{%s}{%s}" target (escape label)

let private inline_pattern = System.Text.RegularExpressions.Regex(@"\*\*(.+?)\*\*|\*(.+?)\*")

/// Text with inline markup, for bullets: `**bold**` -> `\textbf`, `*italic*` -> `\textit`, everything else escaped.
/// A straight quote that opens a word becomes LaTeX's opening quote, so `'Monkey'` prints as ‘Monkey’.
let public markup (s: string) =
    let quoted = System.Text.RegularExpressions.Regex.Replace(s, @"(^|[\s(\[])'", "$1`")
    let sb = System.Text.StringBuilder()
    let mutable last = 0
    for m in inline_pattern.Matches(quoted) do
        sb.Append(escape (quoted.Substring(last, m.Index - last))) |> ignore
        if m.Groups[1].Success then
            sb.Append(@"\textbf{").Append(escape m.Groups[1].Value).Append("}") |> ignore
        else
            sb.Append(@"\textit{").Append(escape m.Groups[2].Value).Append("}") |> ignore
        last <- m.Index + m.Length
    sb.Append(escape (quoted.Substring last)).ToString()

/// The same text with the markers dropped: for model inputs and the raw-text view.
let public plain (s: string) = inline_pattern.Replace(s, "$1$2")
