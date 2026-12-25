/// The fixtures make_fixtures.mjs records from the TypeScript, and an exact comparison against them.
module Ats.Tests.Fixtures

open System
open System.IO
open System.Text.Json
open System.Text.Json.Nodes
open System.Text.Json.Serialization
open NUnit.Framework
open Ats.Types

let private read (group: string) : JsonArray =
    let path = Path.Combine(TestContext.CurrentContext.TestDirectory, "fixtures", group + ".json")
    (JsonNode.Parse(File.ReadAllText path)).AsArray()

let all (group: string) : JsonNode list =
    [ for case in read group -> case ]

let cases (group: string) : TestCaseData seq =
    all group
    |> Seq.map (fun case -> TestCaseData([| box case |]).SetName($"""{group}: {case["name"].GetValue<string>()}"""))

// The TypeScript spells a few things differently from the F# types; these write them its way.

type private ImpactConverter() =
    inherit JsonConverter<Impact>()
    override _.Read(_, _, _) = raise (NotSupportedException())
    override _.Write(writer, value, _) = writer.WriteStringValue((string value).ToLowerInvariant())

type private SuggestionConverter() =
    inherit JsonConverter<Suggestion>()
    override _.Read(_, _, _) = raise (NotSupportedException())
    override _.Write(writer, value, options) =
        match value with
        | Plain text -> writer.WriteStringValue text
        | Structured fields -> JsonSerializer.Serialize(writer, fields, options)

type private BreakdownConverter() =
    inherit JsonConverter<Breakdown>()
    override _.Read(_, _, _) = raise (NotSupportedException())
    override _.Write(writer, value, options) =
        writer.WriteStartObject()
        let property (name: string) (field: 'a) =
            writer.WritePropertyName name
            JsonSerializer.Serialize<'a>(writer, field, options)
        property "formatting" value.Formatting
        property "keywordMatch" value.Keywords
        property "sections" value.Sections
        property "experience" value.Experience
        property "education" value.Education
        writer.WriteEndObject()

let private options =
    let options = JsonSerializerOptions(PropertyNamingPolicy = JsonNamingPolicy.CamelCase)
    options.Converters.Add(ImpactConverter())
    options.Converters.Add(SuggestionConverter())
    options.Converters.Add(BreakdownConverter())
    options

let toJson (value: 'a) : JsonNode =
    JsonSerializer.SerializeToNode<'a>(value, options)

let fromJson<'a> (node: JsonNode) : 'a =
    node.Deserialize<'a>(options)

let private kind (node: JsonNode) : JsonValueKind =
    if isNull node then JsonValueKind.Null else node.GetValueKind()

let private describe (node: JsonNode) : string =
    if isNull node then "null" else node.ToJsonString()

/// Exact: arrays in order, numbers within 1e-9, no property missing or extra.
let assertJson (expected: JsonNode) (actual: JsonNode) : unit =
    let rec compare (path: string) (expected: JsonNode) (actual: JsonNode) =
        let fail () = Assert.Fail $"at {path}: expected {describe expected} but was {describe actual}"
        if kind expected <> kind actual then fail ()
        else
            match kind expected with
            | JsonValueKind.Object ->
                let left, right = expected.AsObject(), actual.AsObject()
                let keys (o: JsonObject) = [ for pair in o -> pair.Key ] |> List.sort
                if keys left <> keys right then fail ()
                for key in keys left do
                    compare $"{path}.{key}" left[key] right[key]
            | JsonValueKind.Array ->
                let left, right = expected.AsArray(), actual.AsArray()
                if left.Count <> right.Count then fail ()
                for i in 0 .. left.Count - 1 do
                    compare $"{path}[{i}]" left[i] right[i]
            | JsonValueKind.Number ->
                if Math.Abs(expected.GetValue<double>() - actual.Deserialize<double>()) > 1e-9 then fail ()
            | JsonValueKind.String ->
                if expected.GetValue<string>() <> actual.GetValue<string>() then fail ()
            | _ -> ()
    compare "$" expected actual

/// F# equality, so lists and tuples compare by value without NUnit's overloads getting in the way.
let equal (expected: 'a) (actual: 'a) : unit =
    if actual <> expected then
        Assert.Fail $"expected %A{expected}\nbut was  %A{actual}"
