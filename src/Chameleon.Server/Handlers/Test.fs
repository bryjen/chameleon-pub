module Chameleon.Server.Handlers.Test

open System
open Giraffe
open Giraffe.EndpointRouting
open Giraffe.ViewEngine
open Microsoft.AspNetCore.Http

open Chameleon.Server.Views.Test

type Endpoint = Giraffe.EndpointRouting.Routers.Endpoint

let private page_handler : HttpHandler = htmlView page

let private ping_handler : HttpHandler =
    htmlView (span [ _class "text-sm" ] [ encodedText "Pong." ])

let private generation_of (ctx: HttpContext) : int =
    match ctx.TryGetQueryStringValue "n" with
    | Some raw ->
        match Int32.TryParse raw with
        | true, n when n >= 0 -> n
        | _ -> 0
    | None -> 0

let private slot_handler (view: int -> XmlNode) : HttpHandler =
    fun next ctx -> htmlView (view (generation_of ctx)) next ctx

let public get_endpoints : Endpoint list = [
    GET [
        route "/test" page_handler
        route "/test/hover-swap" (slot_handler hover_card_slot)
        route "/test/dialog-swap" (slot_handler dialog_slot)
        route "/test/sheet-swap" (slot_handler sheet_slot)
        route "/test/drawer-count" (slot_handler drawer_counter)
    ]
    POST [
        route "/test/ping" ping_handler
    ]
]
