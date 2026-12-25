/// The HTTP plumbing every engine shares: building and reading JSON, one POST with its own timeout, and the
/// retry-with-backoff wrapper.
module Humanizer.Http

open System
open System.Net
open System.Net.Http
open System.Text
open System.Text.Json.Nodes
open System.Threading
open System.Threading.Tasks
open Humanizer.Types

// ---------------------------------------------------------------------------------------------
// JSON building and reading
// ---------------------------------------------------------------------------------------------

let jstr (value: string) : JsonNode = JsonValue.Create(value) :> JsonNode
let jnum (value: float) : JsonNode = JsonValue.Create(value) :> JsonNode
let jint (value: int) : JsonNode = JsonValue.Create(value) :> JsonNode
let jbool (value: bool) : JsonNode = JsonValue.Create(value) :> JsonNode

let jobj (pairs: (string * JsonNode) list) : JsonObject =
    let node = JsonObject()
    for key, value in pairs do
        node[key] <- value
    node

let jarr (items: JsonNode list) : JsonArray =
    let node = JsonArray()
    for item in items do
        node.Add item
    node

/// A named property, or None when it is missing or null.
let child (name: string) (node: JsonNode) : JsonNode option =
    match node with
    | :? JsonObject as o ->
        let mutable value: JsonNode = null
        if o.TryGetPropertyValue(name, &value) && not (isNull value) then Some value else None
    | _ -> None

/// An array element, or None when out of range or null.
let element (index: int) (node: JsonNode) : JsonNode option =
    match node with
    | :? JsonArray as a when index < a.Count && not (isNull a[index]) -> Some a[index]
    | _ -> None

/// A string value, or None when the node is not a string.
let asText (node: JsonNode) : string option =
    match node with
    | :? JsonValue as v ->
        match v.TryGetValue<string>() with
        | true, text -> Some text
        | _ -> None
    | _ -> None

// ---------------------------------------------------------------------------------------------
// Requests
// ---------------------------------------------------------------------------------------------

/// One POST with its own timeout (each call sets its own). A timeout surfaces as
/// TaskCanceledException, which the retry treats as transient; a cancellation by the caller does not.
let postJson
    (deps: Deps)
    (ct: CancellationToken)
    (timeoutSeconds: int)
    (url: string)
    (query: (string * string) list)
    (headers: (string * string) list)
    (body: JsonNode)
    : Task<JsonNode> =
    task {
        use timeout = CancellationTokenSource.CreateLinkedTokenSource(ct)
        timeout.CancelAfter(TimeSpan.FromSeconds(float timeoutSeconds))
        let queryString =
            query
            |> List.map (fun (key, value) -> Uri.EscapeDataString key + "=" + Uri.EscapeDataString value)
            |> String.concat "&"
        let fullUrl = if query.IsEmpty then url else url + "?" + queryString
        use request = new HttpRequestMessage(HttpMethod.Post, fullUrl)
        for name, value in headers do
            request.Headers.TryAddWithoutValidation(name, value) |> ignore
        request.Content <- new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")
        use! response = deps.Http.SendAsync(request, timeout.Token)
        response.EnsureSuccessStatusCode() |> ignore
        let! text = response.Content.ReadAsStringAsync(timeout.Token)
        return JsonNode.Parse text
    }

// ---------------------------------------------------------------------------------------------
// Retry with exponential backoff (retry.py)
// ---------------------------------------------------------------------------------------------

let private maxRetries = 3
let private baseDelaySeconds = 1.0
let private maxDelaySeconds = 30.0
let private transientStatus = set [ 408; 429; 502; 503; 504 ]

/// Transient: the listed statuses, a timeout, or a failure with no status (connection or network). Anything else,
/// including other 4xx responses and a cancellation by the caller, is not retried.
let private isTransient (ct: CancellationToken) (error: exn) : bool =
    match error with
    | :? HttpRequestException as e ->
        if e.StatusCode.HasValue then transientStatus.Contains(int e.StatusCode.Value) else true
    | :? TaskCanceledException -> not ct.IsCancellationRequested
    | :? TimeoutException -> true
    | _ -> false

/// Calls `call` up to 1 + 3 times. Waits 1 s, 2 s, 4 s between tries (capped at 30 s).
let withRetry (deps: Deps) (ct: CancellationToken) (call: unit -> Task<'T>) : Task<'T> =
    task {
        let mutable outcome: 'T option = None
        let mutable attempt = 0
        let mutable failure: exn = null
        while outcome.IsNone && attempt <= maxRetries do
            try
                let! value = call ()
                outcome <- Some value
            with error when isTransient ct error ->
                failure <- error
                if attempt < maxRetries then
                    let delay = min (baseDelaySeconds * Math.Pow(2.0, float attempt)) maxDelaySeconds
                    let wait = TimeSpan.FromSeconds delay
                    // a timeout's own message is "A task was canceled", which reads like the user stopped it
                    let reason =
                        match error with
                        | :? TaskCanceledException -> "the request timed out"
                        | _ -> error.Message
                    deps.OnEvent (Retrying(attempt + 2, maxRetries + 1, wait, reason))
                    do! deps.Delay wait ct
            attempt <- attempt + 1
        match outcome with
        | Some value -> return value
        | None -> return raise failure
    }
