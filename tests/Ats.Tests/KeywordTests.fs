module Ats.Tests.KeywordTests

open System.Text.Json.Nodes
open NUnit.Framework
open Ats.Types
open Ats.Synonyms
open Ats.Keywords
open Ats.Tests.Fixtures

let private synonymCases () = cases "synonyms"
let private groupCases () = cases "synonym-groups"
let private keywordCases () = cases "keywords"

let private text (node: JsonNode) = node.GetValue<string>()

let private strategy (name: string) : Strategy =
    match name with
    | "exact" -> Exact
    | "fuzzy" -> Fuzzy
    | "semantic" -> Semantic
    | other -> failwith $"unknown strategy {other}"

[<TestCaseSource("synonymCases")>]
let ``canonical matches the TypeScript`` (case: JsonNode) =
    assertJson case["expect"] (toJson (canonical (text case["input"])))

[<TestCaseSource("groupCases")>]
let ``the synonym groups match the TypeScript`` (case: JsonNode) =
    assertJson case["expect"] (toJson groups)

[<TestCaseSource("keywordCases")>]
let ``keyword matching matches the TypeScript`` (case: JsonNode) =
    let input = case["input"]
    let result = matchKeywords (text input["resume"]) (text input["job"]) (strategy (text input["strategy"]))
    assertJson case["expect"] (toJson result)

[<Test>]
let ``a short form listed twice takes the later group`` () =
    equal "cost per acquisition" (canonical "cpa")
    equal "kubernetes" (canonical "K8s")

[<Test>]
let ``semantic accepts a substring at 80 percent and exact does not`` () =
    let semantic = matchKeywords "javascript" "java" Semantic
    equal (80, [ "java" ]) (semantic.Score, semantic.SynonymMatched)
    equal [ "java" ] (matchKeywords "javascript" "java" Exact).Missing

[<Test>]
let ``blank and stop-word-only jobs score 100`` () =
    equal 100 (matchKeywords "x" "  " Exact).Score
    equal 100 (matchKeywords "x" "the and of" Exact).Score
