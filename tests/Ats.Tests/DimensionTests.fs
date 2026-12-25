module Ats.Tests.DimensionTests

open System.Text.Json.Nodes
open NUnit.Framework
open Ats.Types
open Ats.Dimensions
open Ats.Tests.Fixtures

let private formattingCases () = cases "formatting"
let private sectionCases () = cases "sections"
let private experienceCases () = cases "experience"
let private educationCases () = cases "education"

let private strings (node: JsonNode) : string list = fromJson<string list> node

let private plainInput : ScoringInput =
    { ResumeText = ""
      ResumeSkills = []
      ResumeSections = []
      ExperienceBullets = []
      EducationText = ""
      HasMultipleColumns = false
      HasTables = false
      HasImages = false
      PageCount = 1
      WordCount = 0
      JobDescription = None }

[<TestCaseSource("formattingCases")>]
let ``formatting matches the TypeScript`` (case: JsonNode) =
    let input = fromJson<ScoringInput> case["input"].["input"]
    let strictness = case["input"].["strictness"].GetValue<double>()
    assertJson case["expect"] (toJson (formatting input strictness))

[<TestCaseSource("sectionCases")>]
let ``sections match the TypeScript`` (case: JsonNode) =
    let result = sections (strings case["input"].["present"]) (strings case["input"].["required"])
    assertJson case["expect"] (toJson result)

[<TestCaseSource("experienceCases")>]
let ``experience matches the TypeScript`` (case: JsonNode) =
    assertJson case["expect"] (toJson (experience (strings case["input"])))

[<TestCaseSource("educationCases")>]
let ``education matches the TypeScript`` (case: JsonNode) =
    assertJson case["expect"] (toJson (education (case["input"].GetValue<string>())))

[<Test>]
let ``formatting is not rounded`` () =
    let result = formatting { plainInput with HasMultipleColumns = true; WordCount = 400 } 0.9
    Assert.That(result.Score, Is.EqualTo(86.5).Within 1e-9)

[<Test>]
let ``degree detection matches inside words`` () =
    let result = education "Studied mathematics at Springfield College 2020"
    equal (80, [ "degree detected: ma"; "field of study detected" ]) (result.Score, result.Notes)

[<Test>]
let ``experience scores bullets`` () =
    let bullets = List.init 8 (sprintf "Built service %d for 100 users")
    equal 100 (experience bullets).Score
    equal 80 (experience (List.take 2 bullets)).Score
    equal [ "no experience bullets found" ] (experience []).Highlights
