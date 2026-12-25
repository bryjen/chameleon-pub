/// Judges how much of a cover letter reads as AI-written, sentence by sentence. Only canned figures for now.
module Chameleon.Server.Ai.Detector

open System
open System.Text.RegularExpressions
open System.Threading
open System.Threading.Tasks

open Chameleon.Common.Types

/// Letter body paragraphs in. None when there is nothing to judge.
type Detector = string list -> CancellationToken -> DetectorReport option Task

/// Splits on whitespace that follows `.`, `!` or `?`, so `Node.js` stays whole.
let split_sentences (text: string) : string list =
    Regex.Split(text.Trim(), @"(?<=[.!?])\s+")
    |> Array.filter (fun sentence -> sentence <> "")
    |> List.ofArray

// The steps of a real detection, in the order `live` runs them.

let private build_request (paragraphs: string list) : string =
    String.concat "\n\n" paragraphs

let private send (document: string) (ct: CancellationToken) : string Task =
    failwith "not implemented: send"

/// The response shape is not modelled until it has been checked against GPTZero's docs.
let private map_response (paragraphs: string list) (raw: string) : DetectorReport =
    failwith "not implemented: map_response"

/// Not wired in: calling it fails at `send`.
let live : Detector =
    fun paragraphs ct ->
        task {
            let! raw = send (build_request paragraphs) ct
            return Some(map_response paragraphs raw)
        }

/// Made up from the sentence's length and place, so the same letter always scores the same.
let private canned_sentence (index: int) (text: string, ends_paragraph: bool) : DetectorSentence =
    let probability = float ((text.Length * 37 + index * 17) % 100) / 100.0
    { Text = text
      AiProbability = probability
      Perplexity = Math.Round(19.0 + (1.0 - probability) * 54.0)
      EndsParagraph = ends_paragraph }

let private canned_report (sentences: DetectorSentence list) : DetectorReport =
    let share (wanted: TextClass) =
        let count =
            sentences
            |> List.filter (fun sentence -> TextClass.of_probability sentence.AiProbability = wanted)
            |> List.length
        float count / float sentences.Length
    let probabilities =
        { Ai = share TextClass.Ai
          Mixed = share TextClass.Mixed
          Human = share TextClass.Human }
    let shares =
        [ TextClass.Ai, probabilities.Ai
          TextClass.Mixed, probabilities.Mixed
          TextClass.Human, probabilities.Human ]
    let largest = shares |> List.map snd |> List.max
    let predicted =
        match shares |> List.filter (fun (_, value) -> value = largest) with
        | [ only, _ ] -> only
        | _ -> TextClass.Mixed
    { Predicted = predicted
      Probabilities = probabilities
      AverageAiProbability = sentences |> List.averageBy _.AiProbability
      FullyAiProbability = 0.05
      Message =
        match predicted with
        | TextClass.Ai -> "Most of this letter reads as AI-written."
        | TextClass.Mixed -> "This letter reads as a mix of human and AI wording."
        | TextClass.Human -> "Most of this letter reads as human-written."
      Sentences = sentences
      Sample = true }

let canned : Detector =
    fun paragraphs _ ->
        let sentences =
            paragraphs
            |> List.collect (fun paragraph ->
                let parts = split_sentences paragraph
                parts |> List.mapi (fun index text -> text, (index = parts.Length - 1)))
            |> List.mapi canned_sentence
        match sentences with
        | [] -> Task.FromResult None
        | _ -> Task.FromResult(Some(canned_report sentences))
