module Ats.Tests.ScorerTests

open System.Text.Json.Nodes
open NUnit.Framework
open Ats.Types
open Ats.Profiles
open Ats.Scorer
open Ats.Tests.Fixtures

let private quirkCases () = cases "quirks"
let private scoreCases () = cases "score"
let private nameCases () = cases "system-name"

let private text (node: JsonNode) = node.GetValue<string>()

[<TestCaseSource("quirkCases")>]
let ``quirks match the TypeScript`` (case: JsonNode) =
    let input = case["input"]
    let profile = Ats.Profiles.all |> List.find (fun profile -> profile.Name = text input["profile"])
    let quirk = profile.Quirks |> List.find (fun quirk -> quirk.Id = text input["id"])
    assertJson case["expect"] (toJson (quirk.Check(fromJson<ScoringInput> input["input"])))

[<TestCaseSource("scoreCases")>]
let ``full scores match the TypeScript`` (case: JsonNode) =
    assertJson case["expect"] (toJson (scoreRules (fromJson<ScoringInput> case["input"])))

[<TestCaseSource("nameCases")>]
let ``system names match the TypeScript`` (case: JsonNode) =
    assertJson case["expect"] (toJson (canonicalSystem (text case["input"])))

[<Test>]
let ``every deduction and quirk fires in the fixtures`` () =
    let issues =
        [ for case in Ats.Tests.Fixtures.all "formatting" do
            yield! fromJson<string list> case["expect"].["issues"] ]
    for issue in
        [ "multi-column layout detected"; "tables detected in resume"; "images or graphics detected"; "resume is 3 pages"
          "resume appears very short"; "resume is quite long"; "unusual characters detected"
          "excessive use of all-caps text"; "inconsistent bullet point styles" ] do
        Assert.That(List.contains issue issues, Is.True, issue)
    let fired =
        [ for case in Ats.Tests.Fixtures.all "quirks" do
            if not (isNull case["expect"]) then yield text case["input"].["id"] ]
        |> set
    equal (set [ for profile in Ats.Profiles.all do for quirk in profile.Quirks -> quirk.Id ]) fired
    equal 11 fired.Count

let private jane : ScoringInput =
    { ResumeText =
        "Jane Doe\njane@example.com\nExperience\nSoftware Engineer\n- Built 3 services in C# used by 10,000 users\nEducation\nBS Computer Science, Example University, 2024\nSkills\nC#, AWS, K8s"
      ResumeSkills = [ "C#"; "AWS"; "K8s" ]
      ResumeSections = [ "contact"; "experience"; "education"; "skills" ]
      ExperienceBullets = [ "Built 3 services in C# used by 10,000 users" ]
      EducationText = "BS Computer Science, Example University, 2024"
      HasMultipleColumns = false
      HasTables = false
      HasImages = false
      PageCount = 1
      WordCount = 30
      JobDescription = Some "We are looking for a software engineer. Required: C#, Amazon Web Services, Kubernetes." }

[<Test>]
let ``scores match the sample run of the TypeScript`` () =
    let results = scoreRules jane
    equal
        [ "Workday", 76; "Taleo", 64; "SuccessFactors", 79; "iCIMS", 79; "Greenhouse", 81; "Lever", 81 ]
        [ for result in results -> result.System, result.OverallScore ]
    equal [ "looking"; "required"; "amazon"; "web"; "kubernetes" ] results.Head.Breakdown.Keywords.Missing

[<Test>]
let ``a resume with no experience still scores`` () =
    let results =
        scoreRules { jane with ExperienceBullets = []; ResumeSections = [ "contact"; "education"; "skills" ] }
    equal 6 results.Length
