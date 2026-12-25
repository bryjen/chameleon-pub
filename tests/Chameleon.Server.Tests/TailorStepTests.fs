module Chameleon.Server.Tests.TailorStepTests

open System.Text.Json
open NUnit.Framework
open Swensen.Unquote

open Chameleon.Common.Types
open Chameleon.Server.Ai
open Chameleon.Server.Core

[<Test>]
let ``the tailor payload carries the parcours text and the job`` () =
    use payload = JsonDocument.Parse(Live.tailor_payload "P" "J")
    let fields = [ for field in payload.RootElement.EnumerateObject() -> field.Name, field.Value.GetString() ]
    test <@ List.sort fields = [ "jobDescription", "J"; "parcours", "P" ] @>

[<Test>]
let ``the source work experience replaces only the experience`` () =
    let source: Resume =
        { Skills = []; Education = []
          Experience = [ { Role = "Engineer"; Org = "Acme"; Location = None; Arrangement = None
                           Dates = { Start = "Jan 2025"; End = "Present" }; Bullets = [ "Built things." ] } ]
          Projects = [] }
    let tailored: Resume =
        { Skills = [ { Label = "Languages"; Items = [ "F#" ] } ]; Education = []; Experience = []; Projects = [] }
    let replaced = Live.with_source_experience source tailored
    test <@ replaced = { tailored with Experience = source.Experience } @>

[<Test>]
let ``the tailor prompt is empty and the parcours text is embedded`` () =
    test <@ Samples.tailor_prompt = "" @>
    test <@ Samples.parcours_text.Contains "## " @>
