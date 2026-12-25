/// Matching job terms against a resume, as strictly as each system does it (`engine/scorer/keyword-matcher.ts`).
module Ats.Keywords

open System
open Ats.Types
open Ats.Text
open Ats.Synonyms

type private Found =
    | Matched
    | BySynonym
    | Missing

/// `jobTerms` are distinct, in the order the lists should come out. This is where a better keyword list would plug in.
let matchTerms (resumeText: string) (jobTerms: string list) (strategy: Strategy) : KeywordResult =
    let resumeTokens = tokenize resumeText
    let resumeTerms = set resumeTokens
    let resumeCanonicals = resumeTokens |> List.map canonical |> set
    let resumeLower = jsLower resumeText

    // either term inside the other, the shorter one at least three long
    let partly (term: string) =
        resumeTerms
        |> Set.exists (fun resumeTerm ->
            (resumeTerm.Contains term || term.Contains resumeTerm) && min resumeTerm.Length term.Length >= 3)

    let find (term: string) =
        if resumeTerms.Contains term then Matched
        elif strategy = Exact then Missing
        elif resumeCanonicals.Contains(canonical term) then BySynonym
        elif strategy = Fuzzy then Missing
        elif partly term then BySynonym
        elif term.Length >= 4 && resumeLower.Contains term then Matched
        else Missing

    let found = [ for term in jobTerms -> term, find term ]
    let those (kind: Found) = [ for term, how in found do if how = kind then term ]
    let matched, synonyms = those Matched, those BySynonym

    let score =
        if jobTerms.IsEmpty then 100
        else
            // a synonym counts for 80% of an exact match
            let effective = float matched.Length + float synonyms.Length * 0.8
            jsRound (min 100.0 (effective / float jobTerms.Length * 100.0))

    { Score = score
      Matched = matched
      Missing = those Missing
      SynonymMatched = synonyms }

/// Matches every distinct token of the job description. Without one, the score is 100.
let matchKeywords (resumeText: string) (jobDescription: string) (strategy: Strategy) : KeywordResult =
    if String.IsNullOrWhiteSpace jobDescription then
        { Score = 100; Matched = []; Missing = []; SynonymMatched = [] }
    else
        matchTerms resumeText (List.distinct (tokenize jobDescription)) strategy
