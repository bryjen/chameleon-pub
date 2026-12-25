module Ats.Tests.RedactTests

open System
open System.Diagnostics
open System.Text.Json.Nodes
open NUnit.Framework
open Ats.Redact
open Ats.Taxonomy
open Ats.Tests.Fixtures

let private taxonomyCases () = cases "taxonomy"
let private redactCases () = cases "redact"
let private headlineCases () = cases "headline"
let private nameCases () = cases "extract-name"

let private text (node: JsonNode) = node.GetValue<string>()

[<TestCaseSource("taxonomyCases")>]
let ``the skills taxonomy matches the TypeScript`` (case: JsonNode) =
    let pairs = [ for domain, names in skills -> [ box domain; box names ] ]
    assertJson case["expect"] (toJson pairs)

[<TestCaseSource("redactCases")>]
let ``redaction matches the TypeScript`` (case: JsonNode) =
    assertJson case["expect"] (toJson (redact (text case["input"])))

[<TestCaseSource("headlineCases")>]
let ``headline names match the TypeScript`` (case: JsonNode) =
    let input = case["input"]
    let found = headlineName (text input["line"]) (text input["handles"]) (input["detailsOnly"].GetValue<bool>())
    assertJson case["expect"] (toJson found)

[<TestCaseSource("nameCases")>]
let ``name extraction matches the TypeScript`` (case: JsonNode) =
    assertJson case["expect"] (toJson (extractName (fromJson<string list> case["input"])))

[<Test>]
let ``redaction keeps what the source keeps`` () =
    let input = "Jane Doe\n020 7946 0958 | janedoe.dev | 1 Example Street, Springfield\nReferences: Robert Smith"
    equal "[name]\n020 7946 0958 | janedoe.dev | 1 Example Street, Springfield\nReferences: Robert Smith" (redact input)

// quadratic patterns would take tens of seconds here
[<Test>]
let ``redaction stays linear on long unbroken runs`` () =
    let runs = [ String('a', 50_000); "x" + String('-', 49_998) + "x"; String.replicate 25_000 "A " ]
    let watch = Stopwatch.StartNew()
    for run in runs do
        equal run (redact run)
    Assert.That(watch.Elapsed.TotalSeconds, Is.LessThan 5.0)
