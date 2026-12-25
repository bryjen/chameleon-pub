module Chameleon.Server.Tests.AtsAdapterTests

open System
open System.Collections.Generic
open System.Net.Http
open System.Text.Json.Nodes
open System.Threading
open System.Threading.Tasks
open Microsoft.Extensions.Configuration
open NUnit.Framework
open Swensen.Unquote

open Chameleon.Common.Types
open Chameleon.Server.Ai
open Chameleon.Server.Config
open global.Ats.Types

let private dates: DateRange = { Start = "2022"; End = "2024" }

let private resume: Resume =
    { Skills = [ { Label = "Languages"; Items = [ "C#"; "Go" ] } ]
      Education =
        [ { School = "Example University"
            Degree = "BSc Computer Science"
            Dates = dates
            Gpa = Some "4.1"
            Notes = [ "Dean's list" ] } ]
      Experience =
        [ { Role = "Developer"
            Org = "Acme"
            Location = None
            Arrangement = None
            Dates = dates
            Bullets = [ "Built **3 services** in 2024" ] } ]
      Projects =
        [ { Name = "Chameleon"
            Url = None
            Stack = [ "F#"; "Giraffe" ]
            Dates = dates
            Bullets = [ "Wrote a *tailoring* pipeline" ] } ] }

let private doc: CvDoc =
    { Text = "# Jane Doe\n> jane@example.com | Montreal\n\n## Skills\nLanguages: C#, Go"
      Resume = resume }

[<Test>]
let ``the scanned text is the resume without markup, education before experience`` () =
    let input = Ats.scoring_input "C# developer" doc
    let expected =
        [ "Jane Doe"
          "jane@example.com | Montreal"
          "Skills"
          "Languages: C#, Go"
          "Education"
          "BSc Computer Science, Example University 2022 - 2024"
          "GPA: 4.1"
          "Dean's list"
          "Experience"
          "Developer, Acme 2022 - 2024"
          "- Built 3 services in 2024"
          "Projects"
          "Chameleon F#, Giraffe"
          "- Wrote a tailoring pipeline" ]
        |> String.concat "\n"
    test <@ input.ResumeText = expected @>
    test <@ input.WordCount = 43 @>
    test <@ input.PageCount = 1 @>
    test <@ input.ResumeSections = [ "contact"; "education"; "experience"; "skills"; "projects" ] @>
    test <@ input.ResumeSkills = [ "C#"; "Go" ] @>
    test <@ input.EducationText = "BSc Computer Science, Example University 2022 - 2024\nGPA: 4.1\nDean's list" @>
    test <@ not input.HasMultipleColumns && not input.HasTables && not input.HasImages @>
    test <@ input.JobDescription = Some "C# developer" @>

[<Test>]
let ``bullets are experience only, without markers`` () =
    test <@ (Ats.scoring_input "" doc).ExperienceBullets = [ "Built 3 services in 2024" ] @>

[<Test>]
let ``a text without header lines still scores`` () =
    let input = Ats.scoring_input "C#" { doc with Text = "" }
    test <@ input.ResumeText.StartsWith "Skills\n" @>

[<Test>]
let ``a blank job is no job`` () =
    test <@ (Ats.scoring_input "  \n " doc).JobDescription = None @>

[<Test>]
let ``empty lists leave their sections out, except education`` () =
    let empty = { Skills = []; Education = []; Experience = []; Projects = [] }
    let input = Ats.scoring_input "C#" { Text = ""; Resume = empty }
    test <@ input.ResumeSections = [ "contact"; "education" ] @>
    test <@ input.PageCount = 1 @>

[<Test>]
let ``a long resume counts as more than one page`` () =
    let long =
        { resume with
            Experience = [ { resume.Experience.Head with Bullets = List.replicate 120 "one two three four five" } ] }
    test <@ (Ats.scoring_input "" { doc with Resume = long }).PageCount = 2 @>

let private failing: Deps =
    { Chat = fun _ _ _ -> Task.FromException<string>(HttpRequestException "no model")
      OnEvent = ignore }

let private scan (deps: Deps) (settings: LlmSettings) (input: Ats.AtsInput) =
    (Ats.live deps settings input ignore CancellationToken.None).Result

[<Test>]
let ``dropped lists what the source had`` () =
    let parcours =
        { resume with Skills = [ { Label = "Languages"; Items = [ "C#"; "Docker" ] } ] }
    let input: Ats.AtsInput = { Parcours = parcours; Job = "Docker and C# developer"; Tailored = doc }
    let report = (scan failing LlmSettings.defaults input).Value
    test <@ not report.Sample @>
    for result in report.Systems do
        test <@ result.Keywords.Dropped = [ "docker" ] @>

let private scored (json: string list) : global.Ats.Pipeline.RunResult =
    { Results = [ for item in json -> global.Ats.LlmScore.normalise (JsonNode.Parse item) ]
      Answered = global.Ats.Pipeline.ByModel }

let private report (run: global.Ats.Pipeline.RunResult) =
    Ats.to_report resume (Ats.scoring_input "C#" doc) run

[<Test>]
let ``unknown systems are dropped and the rest keep their order`` () =
    let run = scored [ """{"system":"Lever"}"""; """{"system":"Unheard Of"}"""; """{"system":"Oracle Taleo"}""" ]
    test <@ (report run).Value.Systems |> List.map _.System = [ Taleo; Lever ] @>

[<Test>]
let ``no known system gives None`` () =
    test <@ report (scored [ """{"system":"Unheard Of"}""" ]) = None @>

[<Test>]
let ``a result carries over to the panel`` () =
    let run =
        scored
            [ """{"system":"Workday","overallScore":81,"passesFilter":true,
                  "breakdown":{"formatting":{"score":90,"issues":["i"],"details":["d"]},
                               "keywordMatch":{"score":70,"matched":["c#"],"missing":["azure"],"synonymMatched":["golang"]},
                               "sections":{"score":85,"present":["skills"],"missing":["summary"]},
                               "experience":{"score":60,"highlights":["h"]},
                               "education":{"score":95,"notes":["n"]}},
                  "suggestions":["plain",{"summary":"s","details":["d1","d2"]}]}""" ]
    let result = (report run).Value.Systems.Head
    test <@ result.Score = 81 && result.Passes @>
    test <@ result.Formatting = { Score = 90; Notes = [ "i"; "d" ] } @>
    test <@ result.Keywords.Score = 70 @>
    test <@ result.Keywords.Matched = [ "c#"; "golang" ] @>
    test <@ result.Keywords.Missing = [ "azure" ] @>
    test <@ result.Sections = { Score = 85; Present = [ "skills" ]; Missing = [ "summary" ] } @>
    test <@ result.Experience = { Score = 60; Notes = [ "h" ] } @>
    test <@ result.Education = { Score = 95; Notes = [ "n" ] } @>
    test <@ result.Suggestions = [ "plain"; "s"; "d1"; "d2" ] @>

let private config (values: (string * string) list) : IConfiguration =
    ConfigurationBuilder()
        .AddInMemoryCollection([ for key, value in values -> KeyValuePair<string, string>(key, value) ])
        .Build()

[<Test>]
let ``missing AI settings still report rule scores`` () =
    let settings = (AtsConfig.From(config [])).Llm
    test <@ settings = LlmSettings.defaults @>
    use http = new HttpClient()
    let deps = { Chat = global.Ats.Llm.openAiCompatible http; OnEvent = ignore }
    let input: Ats.AtsInput = { Parcours = resume; Job = "C# developer"; Tailored = doc }
    let report = (scan deps settings input).Value
    test <@ report.Systems |> List.map _.System = [ Workday; Taleo; Icims; Greenhouse; Lever; SuccessFactors ] @>

[<Test>]
let ``the Foundry settings are the default endpoint and key`` () =
    let settings =
        (AtsConfig.From(
            config
                [ "AI:AzureFoundry:ChatEndpoint", "https://x.services.ai.azure.com/"
                  "AI:AzureFoundry:ApiKey", "k" ]
        ))
            .Llm
    test <@ settings.BaseUrl = "https://x.services.ai.azure.com/openai/v1" @>
    test <@ settings.ApiKey = "k" @>

[<Test>]
let ``config overrides the model`` () =
    let settings =
        (AtsConfig.From(
            config
                [ "Ats:Model", "x"
                  "Ats:BaseUrl", "https://other.test/v1"
                  "Ats:ApiKey", "other"
                  "Ats:Temperature", "0.7"
                  "AI:AzureFoundry:ChatEndpoint", "https://x.services.ai.azure.com/" ]
        ))
            .Llm
    test <@ settings.Model = "x" @>
    test <@ settings.BaseUrl = "https://other.test/v1" @>
    test <@ settings.ApiKey = "other" @>
    test <@ settings.Temperature = 0.7 @>

let private foundry =
    [ "AI:AzureFoundry:ChatEndpoint", "https://x.services.ai.azure.com/"
      "AI:AzureFoundry:ApiKey", "foundry-key" ]

[<Test>]
let ``the Foundry key is not sent to another host`` () =
    for url in [ "https://api.deepseek.com/v1"
                 "http://x.services.ai.azure.com/openai/v1"
                 "https://x.services.ai.azure.com.example.test/openai/v1"
                 "not a url" ] do
        let settings = (AtsConfig.From(config (("Ats:BaseUrl", url) :: foundry))).Llm
        test <@ settings.ApiKey = "" @>

[<Test>]
let ``another path on the Foundry host keeps the Foundry key`` () =
    let url = "https://X.services.ai.azure.com/openai/v1/chat/completions"
    let settings = (AtsConfig.From(config (("Ats:BaseUrl", url) :: foundry))).Llm
    test <@ settings.ApiKey = "foundry-key" @>

let private suggestions (run: global.Ats.Pipeline.RunResult) =
    [ for result in (report run).Value.Systems -> result.System, result.Suggestions ]

[<Test>]
let ``a suggestion goes to the tabs its tags name`` () =
    // the model lists its few suggestions under one system and says which others they are for
    let run =
        scored
            [ """{"system":"Workday"}"""
              """{"system":"Taleo"}"""
              """{"system":"Lever"}"""
              """{"system":"SuccessFactors","suggestions":[
                    {"summary":"a","details":["a1"],"platforms":["Oracle Taleo","Workday"]},
                    {"summary":"b","platforms":["SAP SuccessFactors"]}]}""" ]
    test <@ suggestions run = [ Workday, [ "a"; "a1" ]; Taleo, [ "a"; "a1" ]; Lever, []; SuccessFactors, [ "b" ] ] @>

[<Test>]
let ``a suggestion whose tags lead to no tab stays where it was`` () =
    let run =
        scored
            [ """{"system":"Workday"}"""
              """{"system":"Lever","suggestions":["plain",
                    {"summary":"untagged"},
                    {"summary":"unknown","platforms":["Ashby"]},
                    {"summary":"absent","platforms":["Taleo"]}]}""" ]
    test <@ suggestions run = [ Workday, []; Lever, [ "plain"; "untagged"; "unknown"; "absent" ] ] @>

[<Test>]
let ``a suggestion repeated across systems shows once on each tab`` () =
    let run =
        scored
            [ """{"system":"Workday","suggestions":[{"summary":"a","platforms":["Workday","Lever"]}]}"""
              """{"system":"Lever","suggestions":[{"summary":"a","platforms":["Workday","Lever"]}]}""" ]
    test <@ suggestions run = [ Workday, [ "a" ]; Lever, [ "a" ] ] @>

[<Test>]
let ``a tagged suggestion survives when the system that listed it is not shown`` () =
    let run =
        scored
            [ """{"system":"Taleo"}"""
              """{"system":"Unheard Of","suggestions":[{"summary":"a","platforms":["Taleo"]}]}""" ]
    test <@ suggestions run = [ Taleo, [ "a" ] ] @>

[<Test>]
let ``the report says when the backup rules answered`` () =
    let run = scored [ """{"system":"Workday"}""" ]
    test <@ not (report run).Value.ByRules @>
    test <@ (report { run with Answered = global.Ats.Pipeline.ByRules "boom" }).Value.ByRules @>

[<Test>]
let ``each live scan reports to the callback it was given`` () =
    let events = ResizeArray<global.Ats.Types.RunEvent>()
    let input: Ats.AtsInput =
        { Parcours = { Skills = []; Education = []; Experience = []; Projects = [] }
          Job = "C# developer"
          Tailored =
            { Text = ""
              Resume =
                { Skills = [ { Label = "Languages"; Items = [ "C#" ] } ]; Education = []; Experience = []; Projects = [] } } }
    let scanner = Ats.live failing global.Ats.Types.LlmSettings.defaults
    (scanner input events.Add CancellationToken.None).Result |> ignore
    test <@ events |> Seq.contains (global.Ats.Types.FellBack "no model") @>
