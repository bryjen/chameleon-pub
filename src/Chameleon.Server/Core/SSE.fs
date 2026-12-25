namespace Chameleon.Server.Core

open System
open System.Security.Claims

open System.Threading.Channels
open System.Threading.Tasks
open Giraffe
open Microsoft.AspNetCore.Http

open FsToolkit.ErrorHandling

open Microsoft.Extensions.Configuration

/// Holds a value and notifies subscribers each time it is updated.
/// GetCumulativeState is every Update, in order. The constructor value is not an entry.
/// <example>
/// <code>
/// let progress = ObservableState(0)
/// use _ = progress.Changed.Subscribe(printfn "now %d")
/// progress.Update 50          // prints "now 50"
/// progress.GetState()         // 50
/// progress.GetCumulativeState() // [50]
/// </code>
/// </example>
type ObservableState<'state>(init: 'state) =
    let gate = obj()
    let mutable state = init
    let mutable history = []
    let changed = Event<'state>()

    member _.Changed = changed.Publish

    member _.GetState() =
        lock gate (fun () -> state)

    member _.GetCumulativeState() =
        lock gate (fun () -> history)

    member _.Update (next: 'state) =
        lock gate (fun () ->
            state <- next
            history <- history @ [ next ]
            changed.Trigger next)

    /// Fold the log and subscribe before either lock is released.
    /// The writer must not call back into this instance.
    member internal _.SubscribeAndWriteSnapshot (preamble: 'state list -> 'state list) (write: 'state -> unit) =
        lock gate (fun () ->
            let subscription = changed.Publish.Subscribe write
            preamble history |> List.iter write
            subscription)

[<RequireQualifiedAccess>]
module SSE =
    // whether to continue sse or not
    type Signal =
        | Continue
        | Stop
        
    /// Streams `os` as Server-Sent Events. Writes `preamble` of the log, then each later update, until `on_state` returns Stop or the client disconnects.
    let start<'a>
            (ctx: HttpContext)
            (serialize: 'a -> string)
            (os: ObservableState<'a>)
            (preamble: 'a list -> 'a list)
            (on_state: 'a -> Signal)
            : Task =
        task {
            ctx.Response.ContentType <- "text/event-stream"
            ctx.Response.Headers.CacheControl <- "no-cache"
            ctx.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpResponseBodyFeature>().DisableBuffering()

            let ct = ctx.RequestAborted
            let ch = Channel.CreateUnbounded<'a>()
            use _ =
                os.SubscribeAndWriteSnapshot preamble (fun s -> ch.Writer.TryWrite s |> ignore)

            try
                let mutable go = true
                while go do
                    let! state = ch.Reader.ReadAsync(ct)
                    do! ctx.Response.WriteAsync($"data: {serialize state}\n\n", ct)
                    do! ctx.Response.Body.FlushAsync(ct)
                    go <- (on_state state = Continue)
            with :? OperationCanceledException -> ()  // i.e. client leaves
        }