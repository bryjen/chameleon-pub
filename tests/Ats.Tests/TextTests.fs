module Ats.Tests.TextTests

open System.Text.Json.Nodes
open NUnit.Framework
open Ats.Text
open Ats.Tests.Fixtures

let private tokenizeCases () = cases "tokenize"

[<TestCaseSource("tokenizeCases")>]
let ``tokenize matches the TypeScript`` (case: JsonNode) =
    assertJson case["expect"] (toJson (tokenize (case["input"].GetValue<string>())))

[<Test>]
let ``jsRound rounds halves up`` () =
    equal [ 1; 3; -2 ] [ jsRound 0.5; jsRound 2.5; jsRound -2.5 ]

[<Test>]
let ``tokenize trims edge punctuation but keeps hash and plus`` () =
    equal [ "senior"; "c#"; "net"; "c++"; "dev" ] (tokenize "Senior C# / .NET, C++ dev.")
