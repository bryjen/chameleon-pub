module Chameleon.Server.Tests.OverlayTests

open System.Net
open System.Text.RegularExpressions
open NUnit.Framework
open Swensen.Unquote
open Giraffe.ViewEngine
open Thoth.Json.System.Text.Json
open Chameleon.Common
open Chameleon.Server.Components

[<Test>]
let ``the drawer demo's counter asks for the next number and can go back to zero`` () =
    let html = Chameleon.Server.Views.Test.drawer_counter 3 |> RenderView.AsString.htmlNode

    test <@ html.Contains ">3<" @>
    test <@ html.Contains "hx-get=\"/test/drawer-count?n=4\"" @>
    test <@ html.Contains "hx-get=\"/test/drawer-count?n=0\"" @>
    // Each swap replaces the counter itself, so the new buttons carry the new numbers.
    test <@ html.Contains "id=\"drawer-counter\"" @>
    test <@ html.Contains "hx-target=\"#drawer-counter\"" @>

[<Test>]
let ``a drawer mounts an overlay island that knows its side and title`` () =
    let html =
        Overlay.drawer OverlaySide.Bottom [ encodedText "Open" ] "Set details" [ encodedText "Body" ]
        |> RenderView.AsString.htmlNode

    let encoded =
        Regex.Match(html, "data-mount=\"([^\"]*)\"").Groups[1].Value |> WebUtility.HtmlDecode

    match Decode.fromString Codecs.componentDecoder encoded with
    | Ok (Component.Overlay spec) ->
        test <@ spec.Kind = OverlayKind.Drawer OverlaySide.Bottom @>
        test <@ spec.Title = Some "Set details" @>
    | other -> Assert.Fail $"not an overlay: {other}"
