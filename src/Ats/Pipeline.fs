/// The model's score when it can be had, the rules' otherwise.
module Ats.Pipeline

open System
open System.Threading
open System.Threading.Tasks
open Ats.Types
open Ats.Scorer
open Ats.LlmScore

type AnsweredBy =
    | ByModel
    | ByRules of reason: string

type RunResult =
    { Results: ScoreResult list
      Answered: AnsweredBy }

/// Any failure of the model falls back to the rules. The caller cancelling is not a failure.
let score
    (deps: Deps)
    (settings: LlmSettings)
    (ct: CancellationToken)
    (input: ScoringInput)
    : Task<RunResult> =
    task {
        try
            let! results = scoreLlm deps settings ct input.ResumeText input.JobDescription
            ct.ThrowIfCancellationRequested()
            return { Results = results; Answered = ByModel }
        with error ->
            // whatever the chat call threw on its way out, a cancelled caller gets a cancellation
            ct.ThrowIfCancellationRequested()
            // a timeout's own message is "A task was canceled", which reads like the user stopped it
            let reason =
                match error with
                | :? OperationCanceledException -> "the request timed out"
                | _ -> error.Message
            deps.OnEvent (FellBack reason)
            return { Results = scoreRules input; Answered = ByRules reason }
    }
