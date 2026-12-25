---
name: sse-event-log
description: >-
  Rewrite or extend a LangApp Server-Sent Events stream so a reconnect gets one
  folded preamble and then live deltas. Use when changing ObservableState,
  SSE.start, TranscriptEvent, ClientConnected, a job event log, or a refresh
  that must keep earlier events. The transcript job is the worked example of
  this shape, not the shape itself.
---

# SSE event log

A subscriber who arrives late has to see the work so far, then the same live events a subscriber who was there from the start still receives. Sending only `GetState()` fails that, because the cell's latest value is one event and the earlier ones are gone. Replaying the raw log also fails it: partial events are noisy, and a client that appends will double-count anything that lands in both the replay and the live tail.

The shape that holds both is three pieces.

1. The job appends each domain event to a log.
2. On subscribe, a function folds that log into a short preamble. The preamble is one synthetic event that already contains the accumulated fields, plus a terminal event when the log has already ended.
3. Events that happen after the subscribe are written unchanged.

`ObservableState` and `SSE.start` are the reusable pieces. They know nothing about a particular union. The transcript job is one implementation: its fold, its synthetic case, and its client match are the example to copy, not types every stream should reuse.

## Cell

`ObservableState` in `src/LangApp.Server/Core/SSE.fs` keeps two values under one lock.

`GetState` is the latest `Update`. `GetCumulativeState` is every `Update`, oldest first. The constructor argument is only the cell's value before the first `Update`. It is not a log entry. That matters when the constructor is a stand-in for "nothing has happened yet": if it were logged, the fold would have to special-case a value the job never pushed.

`Update` assigns the latest value, appends it, and triggers `Changed` before it releases the lock. `SubscribeAndWriteSnapshot` holds that same lock, subscribes, then writes whatever the preamble function returns. The writer may only enqueue. A callback that calls `Update` or `GetCumulativeState` deadlocks, because `Changed.Trigger` runs on the thread that holds the lock.

The lock is the whole reason the subscribe and the fold are one method. Reading `GetCumulativeState` and then subscribing lets an `Update` fall in the gap. That event is already inside the preamble and also arrives live. For an event the client appends, the gap is a duplicate.

`SSE.start` does not choose the fold. Its `preamble` argument is `'a list -> 'a list`, supplied by the handler that owns the union. The stream then writes each preamble event, then each later `Update`, until `on_state` returns `Stop` or the client disconnects.

## Preamble

The job pushes domain events only. The synthetic case is built when a browser subscribes, and the job never passes it to `Update`. A second subscriber folds the same domain log and gets their own preamble. The first subscriber's preamble is not an entry the second fold has to ignore.

The function returns at least the synthetic case, including when the log is empty. That empty preamble is the initial screen, so the client has one way to start instead of a separate "pending" event.

When the log already ends on a terminal event, append that one event after the synthetic case. Do not append the rest of the log. Those events are already fields of the synthetic case. `on_state` returns `Continue` for the synthetic case and `Stop` for the terminal event, so a subscriber who arrives after the job has finished still receives the accumulated fields and then the event that closes the socket.

A tuple is enough for the synthetic case when only the handler constructs it and the client matches it. A record is for a value that is passed around.

## Worked example: the transcript job

This is one stream that uses the shape. The union, the fold, and the status sentences belong to this job.

`TranscriptEvent` in `src/LangApp.Common/Mounts.fs` is the wire type. Codecs stay `Encode.Auto.generateEncoder` and `Decode.Auto.generateDecoder` on that concrete union. Rebuild the client after changing it. `WebRoot/js/app.js` is generated.

```fsharp
type TranscriptEvent =
    | ClientConnected of audioUrl: string option * partial: string option * utterances: Utterance list
    | SttCompleted of audioUrl: string
    | Transcribing of text: string
    | Utterance of utterance: Utterance
    | TranscriptCompleted of transcript: Transcript
    | Failed of message: string
```

`ClientConnected` is the synthetic case. The other cases are what the background job pushes. `SttCompleted` records the audio URL once. `Transcribing` is the current hypothesis and fires often. `Utterance` is one committed line. `TranscriptCompleted` carries the saved transcript id the client uses for `replaceState` and the `/posted` fetch. `Failed` carries the error. Those last two do not fit the triple, so they stay events.

The job is constructed with `ObservableState(TranscriptEvent.ClientConnected (None, None, []))`. That triple is the cell's initial value. It is not in the log. Callbacks call `Update` with `SttCompleted`, `Transcribing`, `Utterance`, `TranscriptCompleted`, and `Failed` only.

`fold_sse_event_history` sits inside `transcript_events_handler` in `src/LangApp.Server/Handlers/Transcript.fs`. It is the `preamble` passed to `SSE.start`. Three filters read the same log and do not depend on each other:

- `List.tryPick` of `SttCompleted` fills `audioUrl`. This pipeline records one, so the first pick is that URL.
- `List.choose` of `Utterance` keeps every committed line, in log order.
- `List.rev` then `List.tryPick` of `Transcribing` fills `partial`. No hypothesis yet is `None`.

`ClientConnected`, `Failed`, and `TranscriptCompleted` are skipped by those filters. `List.tryLast` then appends a trailing `Failed` or `TranscriptCompleted` after the triple. The stream's `on_state` stops on those two cases.

A log mid-transcription:

```
SttCompleted    …/a.mp3              →  audio
Transcribing    "We"
Transcribing    "We should"
Utterance       "We should leave."   →  utterances
Transcribing    "now"
Utterance       "Now or never."      →  utterances
Transcribing    "The train"          →  partial
```

folds to one event:

```fsharp
ClientConnected (Some "…/a.mp3", Some "The train", ["We should leave."; "Now or never."])
```

An empty log folds to `ClientConnected (None, None, [])`. A log that ends in `Failed` sends the triple and then `Failed`. The failed job stays in the dictionary, so a refresh still has the utterances collected before the failure. A finished job is removed, and the page renders the stored transcript instead of this stream.

On the client, `TranscriptJob.fs` replaces `AudioUrl`, `Partial`, and `Utterances` from `ClientConnected`. Status is "Working on the video…" when `audioUrl` is `None`, and "Audio is ready. Writing the transcript…" when it is `Some`. Later `Utterance` events still append, and later `Transcribing` events still replace the partial, which is the same fold a subscriber who was connected the whole time already ran one event at a time. The listener closes the socket on `TranscriptCompleted` and `Failed` only, so the preamble does not end the stream.

## Another stream

Copy the shape. Leave the transcript names in the transcript files.

1. Define the domain events the job will `Update`, and one synthetic case whose fields are what a late subscriber must already have. Leave terminal payloads as their own events when they carry something the synthetic case does not.
2. Construct the cell with a value that means "nothing yet", and do not treat that value as a log entry.
3. Write the fold beside the route. It returns the synthetic case for every log, and appends the terminal event when the log has already ended.
4. Pass that function to `SSE.start`. Stop on the terminal event, including when it was part of the preamble.
5. On the client, the synthetic case replaces the accumulated model. Later events use the same arms a subscriber who was there from the start already has.
