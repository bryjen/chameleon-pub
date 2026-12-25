/// Scores a cover letter against its job. The instructions are empty in the public tree.
module Chameleon.Server.Ai.Evaluate

open System
open System.IO
open System.Reflection
open System.Text
open System.Text.Json
open System.Threading
open System.Threading.Tasks

open Chameleon.Common.Types
open Chameleon.Server.Ai.Primitives
open Chameleon.Server.Config

type Criterion = {
    Name: string
    /// 1 to 5.
    Score: int
    /// The sentence of the letter that most supports the score, or "none".
    Quote: string
    Reason: string
}

type Report = {
    /// Out of 5, to one decimal.
    Overall: float
    /// Whether the stock-phrase or unsupported-claim limit held the overall score down.
    Capped: bool
    Criteria: Criterion list
    /// Made-up figures, for a run that does not use live AI.
    Sample: bool
}

/// One criterion as the model returns it.
type Scored = { Score: int; Quote: string; Reason: string }

/// The shape the model is asked for. A field per criterion, so none can be left out.
type Reply = {
    EmployerSpecificity: Scored
    Evidence: Scored
    Relevance: Scored
    Voice: Scored
    Clarity: Scored
    Cliches: Scored
    UnsupportedClaims: int
}

/// None when the model's reply is not a usable review.
type Reviewer = Model -> string -> CoverLetter -> Resume -> CancellationToken -> Report option Task

let private weighted_rows (reply: Reply) : (string * decimal * Scored) list = [
    "Employer specificity", 0.25m, reply.EmployerSpecificity
    "Evidence", 0.25m, reply.Evidence
    "Relevance", 0.20m, reply.Relevance
    "Voice", 0.10m, reply.Voice
    "Clarity", 0.10m, reply.Clarity
    "Clichés", 0.10m, reply.Cliches
]

/// The overall score is worked out here, not by the model, with the prompt's weights and limit.
let private to_report (sample: bool) (reply: Reply) : Report =
    let rows = weighted_rows reply
    let weighted = rows |> List.sumBy (fun (_, weight, scored) -> weight * decimal scored.Score)
    // Six or more stock phrases is what scores cliches a 1.
    let capped = (reply.Cliches.Score = 1 || reply.UnsupportedClaims >= 6) && weighted > 2.5m
    let overall = if capped then 2.5m else Math.Round(weighted, 1, MidpointRounding.AwayFromZero)
    { Overall = float overall
      Capped = capped
      Criteria =
        rows
        |> List.map (fun (name, _, scored) ->
            { Name = name; Score = scored.Score; Quote = scored.Quote; Reason = scored.Reason })
      Sample = sample }

let private is_usable (reply: Reply) : bool =
    not (isNull (box reply))
    && weighted_rows reply
       |> List.forall (fun (_, _, scored) -> not (isNull (box scored)) && scored.Score >= 1 && scored.Score <= 5)

/// The evaluation instructions. Empty in the public tree; only the output contract below is kept. The overall
/// score is computed here and the reply shape comes from the schema.
let private instructions : Lazy<string> =
    lazy
        ""
        + "\n\nReturn one JSON object. For each criterion give `score`, `quote` (the sentence, or \"none\") and `reason` (one sentence). "
        + "`unsupportedClaims` is the number of unsupported claims counted under evidence. Do not compute an overall score."

let private block (label: string) (text: string) = $"{label}:\n\"\"\"\n{text}\n\"\"\""

let live (ai: AiConfig) : Reviewer =
    fun model job letter resume ct ->
        task {
            let client = configure_chat_client_for<Reply> ai model
            let payload =
                String.concat "\n\n" [
                    block "JOB_POSTING" job
                    block "COVER_LETTER" (letter.Salutation :: letter.Paragraphs |> String.concat "\n\n")
                    block "RESUME" (JsonSerializer.Serialize(resume, json_options)) ]
            let! raw = perform_oneshot ct ignore client instructions.Value payload
            let reply =
                try Some (JsonSerializer.Deserialize<Reply>(ResponseProcessing.strip_json_code_fence raw, json_options))
                with :? JsonException -> None
            return reply |> Option.filter is_usable |> Option.map (to_report false)
        }

let canned : Reviewer =
    let scored score reason = { Score = score; Quote = "none"; Reason = reason }
    let reply =
        { EmployerSpecificity = scored 4 "Ties the experience to the company's product, briefly."
          Evidence = scored 5 "Claims come with projects, tools and outcomes."
          Relevance = scored 4 "Covers the main tasks; teamwork is light."
          Voice = scored 4 "Reads as one person's point of view."
          Clarity = scored 4 "Easy to follow."
          Cliches = scored 5 "No stock phrases."
          UnsupportedClaims = 0 }
    fun _ _ _ _ _ -> Task.FromResult(Some (to_report true reply))
