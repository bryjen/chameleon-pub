module Chameleon.Server.Tests.ReviewTests

open NUnit.Framework
open Swensen.Unquote

open System
open System.Threading
open Giraffe.ViewEngine
open Chameleon.Common.Types
open Chameleon.Server
open Chameleon.Server.Ai

[<Test>]
let ``a sentence is classed by its AI probability`` () =
    test <@ TextClass.of_probability 0.65 = TextClass.Ai @>
    test <@ TextClass.of_probability 0.35 = TextClass.Human @>
    test <@ TextClass.of_probability 0.5 = TextClass.Mixed @>

[<Test>]
let ``an ATS score has a rating`` () =
    test <@ AtsRating.of_score 80 = AtsRating.Excellent @>
    test <@ AtsRating.of_score 79 = AtsRating.Good @>
    test <@ AtsRating.of_score 70 = AtsRating.Good @>
    test <@ AtsRating.of_score 69 = AtsRating.NeedsWork @>

let private sample_parcours: Resume =
    { Skills = []; Education = []; Experience = []; Projects = [] }

[<Test>]
let ``the canned ATS scan covers six systems and says it is sample data`` () =
    let input: Ats.AtsInput =
        { Parcours = sample_parcours
          Job = "Build software."
          Tailored = { Text = ""; Resume = sample_parcours } }

    let report = (Ats.canned input ignore CancellationToken.None).Result.Value
    let workday = report.Systems |> List.find (fun result -> result.System = Workday)

    test <@ report.Systems |> List.map _.System = [ Workday; Taleo; Icims; Greenhouse; Lever; SuccessFactors ] @>
    test <@ report.Sample @>
    test <@ workday.Score = 72 @>
    test <@ workday.Keywords.Matched.Length = 12 @>

let private detect (paragraphs: string list) : DetectorReport option =
    (Detector.canned paragraphs CancellationToken.None).Result

[<Test>]
let ``sentences split after end punctuation, not inside a word`` () =
    test <@ Detector.split_sentences "I use Node.js. It works! Really?" = [ "I use Node.js."; "It works!"; "Really?" ] @>

[<Test>]
let ``the last sentence of each paragraph is marked, with or without punctuation`` () =
    let report = (detect [ "A one. B two"; "  "; "C three." ]).Value
    test <@ report.Sentences |> List.map _.Text = [ "A one."; "B two"; "C three." ] @>
    test <@ report.Sentences |> List.map _.EndsParagraph = [ false; true; true ] @>

[<Test>]
let ``the canned detector is repeatable, in range and says it is sample data`` () =
    let paragraphs = [ "I build web apps. I like F#."; "Thank you for your time." ]
    let report = (detect paragraphs).Value
    test <@ detect paragraphs = Some report @>
    test <@ report.Sample @>
    test <@ report.Sentences |> List.forall (fun s -> s.AiProbability >= 0.0 && s.AiProbability <= 1.0) @>

[<Test>]
let ``a letter with no text gives no report`` () =
    test <@ detect [] = None @>
    test <@ detect [ "  " ] = None @>

let private finished_run () : TailorRun =
    { Id = Guid.NewGuid()
      JobDescription = "Build software."
      Config = TailorConfig.initial
      Docs = Some { Cv = { Text = ""; Resume = sample_parcours }; Cover = None }
      Events = [] }

let private html (node: XmlNode) : string = RenderView.AsString.htmlNode node

[<Test>]
let ``the review page asks for the detector panel only when told to`` () =
    let page (show_detector: bool) =
        Views.Review.page None "Ada" (finished_run ()) "Build software." show_detector |> html
    let without = page false
    test <@ without.Contains "/review/ats" @>
    test <@ not (without.Contains "/review/detector") @>
    test <@ (page true).Contains "/review/detector" @>

let private run_with_letter () : TailorRun =
    let letter = { Company = "Acme"; Salutation = "Dear team,"; Paragraphs = [ "I build software." ] }
    { finished_run () with
        Docs =
            Some
                { Cv = { Text = ""; Resume = sample_parcours }
                  Cover = Some { Text = ""; Draft = ""; Humanized = ""; Letter = letter } } }

[<Test>]
let ``the letter review loads by itself, with no button to run it`` () =
    let page = Views.Review.page None "Ada" (run_with_letter ()) "Build software." true |> html
    test <@ page.Contains "/review/letter" @>
    test <@ not (page.Contains "Run review") @>
    test <@ not (page.Contains "hx-post") @>
    test <@ page.Contains "our own internal evaluations" @>

[<Test>]
let ``a run with no letter asks for no letter review`` () =
    let page = Views.Review.page None "Ada" (finished_run ()) "Build software." false |> html
    test <@ not (page.Contains "/review/letter") @>
    test <@ page.Contains "This run has no cover letter to review." @>

[<Test>]
let ``an ATS report with no systems mounts nothing`` () =
    let fragment = Views.Review.ats_panel { Systems = []; Sample = true; ByRules = false } |> html
    test <@ not (fragment.Contains "data-mount") @>

[<Test>]
let ``letter text cannot break out of the island's attribute`` () =
    let report = (detect [ "He said \"<b>\" & left." ]).Value
    let fragment = Views.Review.detector_panel report |> html
    test <@ fragment.Contains "data-mount=" @>
    test <@ not (fragment.Contains "<b>") @>
    test <@ fragment.Contains "&lt;b&gt;" || fragment.Contains "\\u003Cb\\u003E" @>
