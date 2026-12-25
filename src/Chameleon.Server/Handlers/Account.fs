/// The account page, reached from the avatar menu in the header.
module Chameleon.Server.Handlers.Account

open Giraffe
open Giraffe.EndpointRouting

open Chameleon.Server
open Chameleon.Server.Handlers
open Chameleon.Server.Views

type Endpoint = Giraffe.EndpointRouting.Routers.Endpoint

let public get_endpoints (resolved: ResolvedServices) : Endpoint list = [
    GET [
        route "/account" (for_user resolved.UserRepo (fun auth _ -> htmlView (Account.page auth)))
    ]
]
