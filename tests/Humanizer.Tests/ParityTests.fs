/// Recorded behaviour: every case in the fixtures must come out as recorded. Pipeline cases compare the text, the steps and every request made; config cases
/// compare the resolved settings or the error; pure cases compare the helper functions one by one.
module Humanizer.Tests.ParityTests

open System.Net
open System.Text.Json.Nodes
open System.Threading
open NUnit.Framework
open Humanizer.Types
open Humanizer.Http
open Humanizer.Translators
open Humanizer.Tests.Fakes

let private str (key: string) (node: JsonNode) : string =
    child key node |> Option.bind asText |> Option.defaultValue ""

let private strings (key: string) (node: JsonNode) : string list =
    match child key node with
    | Some (:? JsonArray as items) -> [ for item in items -> (asText item |> Option.defaultValue "") ]
    | _ -> []

let private cases (name: string) : TestCaseData seq =
    fixture name
    |> Seq.map (fun case ->
        TestCaseData([| box case |]).SetName(str "name" case))

let private check (label: string) (expected: JsonNode) (actual: JsonNode) =
    Assert.That(canonical actual, Is.EqualTo(canonical expected), label)

// ---------------------------------------------------------------------------------------------
// Pipeline: text, steps and requests, or the error
// ---------------------------------------------------------------------------------------------

let private runPipeline (case: JsonNode) : JsonNode =
    let settings = settingsOf (child "config" case).Value
    let strength = Strength.parse (str "strength" case)
    let protect = strings "protect" case
    let handler = Handler(reply)
    let deps = deps handler (envOf case) (ResizeArray())
    let outcome =
        try
            let result =
                Humanizer.Pipeline.run deps CancellationToken.None settings (str "input" case) "en" strength protect
                |> fun task -> task.GetAwaiter().GetResult()
            let steps =
                result.Steps
                |> List.map (fun step ->
                    jobj
                        [ "step", jint step.Index
                          "engine", jstr (Engine.label step.Engine)
                          "direction", jstr step.Direction
                          "output", jstr step.Output
                          "length", jint step.Length ]
                    :> JsonNode)
            jobj [ "text", jstr result.Text; "steps", jarr steps :> JsonNode ]
        with error ->
            jobj [ "error", errorOf error ]
    outcome["calls"] <- jarr [ for call in handler.Calls -> call ]
    outcome :> JsonNode

[<TestFixture>]
type PipelineParity() =
    static member Cases : TestCaseData seq = cases "pipeline"

    [<TestCaseSource(nameof PipelineParity.Cases)>]
    member _.MatchesFixture(case: JsonNode) =
        check "pipeline" (child "expect" case).Value (runPipeline case)

// ---------------------------------------------------------------------------------------------
// LLM config resolution
// ---------------------------------------------------------------------------------------------

let private resolveCase (case: JsonNode) : JsonNode =
    let settings = settingsOf (child "config" case).Value
    let deps = deps (Handler(reply)) (envOf case) (ResizeArray())
    try
        let resolved = Humanizer.Llm.resolve deps settings
        let headers : JsonNode =
            if resolved.ExtraHeaders.IsEmpty then null
            else jobj [ for name, value in resolved.ExtraHeaders -> name, jstr value ] :> JsonNode
        jobj
            [ "resolved",
              jobj
                  [ "provider", jstr resolved.Provider
                    "display_name", jstr resolved.DisplayName
                    "base_url", jstr resolved.BaseUrl
                    "model", jstr resolved.Model
                    "temperature", jnum resolved.Temperature
                    "api_key", jstr resolved.ApiKey
                    "extra_headers", headers ] :> JsonNode ]
        :> JsonNode
    with error ->
        jobj [ "error", errorOf error ] :> JsonNode

[<TestFixture>]
type ResolveParity() =
    static member Cases : TestCaseData seq = cases "resolve"

    [<TestCaseSource(nameof ResolveParity.Cases)>]
    member _.MatchesFixture(case: JsonNode) =
        let expected = (child "expect" case).Value
        let actual = resolveCase case
        match child "error" expected with
        | Some error when (str "message" error).StartsWith("Unsupported LLM provider", System.StringComparison.Ordinal) ->
            // The recorded message lists providers this library does not have, so only the kind is compared.
            Assert.That(str "kind" (child "error" actual).Value, Is.EqualTo(str "kind" error))
        | _ -> check "resolve" expected actual

// ---------------------------------------------------------------------------------------------
// Pure helpers: plan, split, token cap, prompt, protect markup, URL, protected terms
// ---------------------------------------------------------------------------------------------

let private pure () : JsonObject =
    let path = System.IO.Path.Combine(System.AppContext.BaseDirectory, "fixtures", "pure.json")
    JsonNode.Parse(System.IO.File.ReadAllText(path, System.Text.Encoding.UTF8)).AsObject()

let private each (name: string) : JsonNode list =
    let root = pure ()
    [ for item in root.[name].AsArray() -> item ]

[<TestFixture>]
type PureParity() =

    [<Test>]
    member _.Plan() =
        for case in each "plan" do
            let llm, pivots, code = Humanizer.Pipeline.plan (Strength.parse (str "strength" case)) (str "intermediate" case)
            let actual =
                jobj
                    [ "llm", jarr [ for l in llm -> jstr l :> JsonNode ]
                      "pivots", jarr [ for p in pivots -> jstr p :> JsonNode ]
                      "code", jstr code ]
            check (sprintf "plan %s/%s" (str "strength" case) (str "intermediate" case)) (child "expect" case).Value actual

    [<Test>]
    member _.Split() =
        for case in each "split" do
            let maxLen = (child "max_len" case).Value.GetValue<int>()
            let actual = jarr [ for chunk in splitText (str "text" case) maxLen -> jstr chunk :> JsonNode ]
            check (sprintf "split %A" (str "text" case)) (child "expect" case).Value actual

    [<Test>]
    member _.TokenCap() =
        for case in each "token_cap" do
            let actual = jint (Humanizer.Rewrite.tokenCap (str "text" case))
            check (sprintf "token cap of %d chars" ((str "text" case).Length)) (child "expect" case).Value actual

    [<Test>]
    member _.Instruction() =
        for case in each "instruction" do
            let actual = jstr (Humanizer.Rewrite.instruction (str "target" case) (str "text" case))
            check "instruction" (child "expect" case).Value actual

    [<Test>]
    member _.Mark() =
        for case in each "mark" do
            let wrap = if str "wrap" case = "azure" then azureDictionary else deeplTag
            let marked, flag = markProtected (str "text" case) (strings "terms" case) wrap
            let actual = jobj [ "marked", jstr marked; "flag", jbool flag ]
            check (sprintf "mark %s %A" (str "wrap" case) (str "text" case)) (child "expect" case).Value actual

    [<Test>]
    member _.Unmark() =
        for case in each "unmark" do
            check "unmark" (child "expect" case).Value (jstr (unmark (str "text" case)))

    [<Test>]
    member _.NormalizeUrl() =
        for case in each "normalize_url" do
            check "normalize url" (child "expect" case).Value (jstr (Humanizer.Llm.normalizeUrl (str "base" case)))

    [<Test>]
    member _.ProtectedTerms() =
        for case in each "protected_terms" do
            let deps = deps (Handler(reply)) (envOf case) (ResizeArray())
            let actual = jarr [ for term in Humanizer.Pipeline.protectedTerms deps (strings "protect" case) -> jstr term :> JsonNode ]
            check "protected terms" (child "expect" case).Value actual
