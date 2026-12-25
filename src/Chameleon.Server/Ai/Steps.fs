/// The pipeline's swappable steps. Each has a canned and a live version; `Ai.Mod` runs them in order.
module Chameleon.Server.Ai.Steps

open System.Threading
open System.Threading.Tasks

open Chameleon.Common.Types

/// How the pipeline reports progress to whoever is watching the run.
type TailorCallbacks =
    { OnStep: TailorStep -> StepStatus -> int -> unit
      OnSubstep: TailorStep -> int -> unit
      OnLog: TailorLog -> unit }

/// What a step gets from the pipeline. Steps log and move substeps; the pipeline owns `OnStep`.
/// `Log` is safe to call from several threads at once.
type StepCtx =
    { Log: LogLevel -> string -> unit
      Substep: int -> unit
      Model: Model
      Ct: CancellationToken }

/// Substep indexes match the labels the client shows for each step (`Islands/TailorJob.fs`).
type TailorSteps =
    { /// Raw, substeps 0-1: source resume + job description -> tailored resume.
      TailorCv: StepCtx -> Resume -> string -> Resume Task
      /// Raw, substep 2: tailored resume + job description -> letter body.
      WriteCover: StepCtx -> CoverSpec -> Resume -> string -> CoverLetter Task
      /// Humanize: letter paragraphs in, same number out. The bool is whether the output is checked before it is
      /// passed on (`TailorConfig.HumanizerChecks`).
      Humanize: StepCtx -> HumanizerStrength -> bool -> Resume -> string list -> string list Task
      /// Touchup: the resume, the drafted paragraphs, then the humanized ones; the humanized ones come out,
      /// with whatever the rewrite dropped or changed put back. Same number of paragraphs in and out.
      Touchup: StepCtx -> Resume -> string list -> string list -> string list Task }
