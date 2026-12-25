namespace Chameleon.Server.Core.Repo

open System
open System.Collections.Concurrent
open System.Threading
open System.Threading.Tasks

open FsToolkit.ErrorHandling

open Chameleon.Common.Types
open Chameleon.Server.Core

type Ct = CancellationToken

[<AutoOpen>]
module private InMemoryStore =
    let runs: TailorRun list ref = ref []
    /// Which user started each run. Runs are only ever read through their owner.
    let run_owners = ConcurrentDictionary<Guid, Guid>()
    let users: User list ref = ref []

/// The users who have signed in. Kept in memory: a restart signs everyone out and forgets them.
type UserRepo =
    { TryGetUser: Ct -> string -> TaskResult<User option, string>
      TryGetUserById: Ct -> Guid -> TaskResult<User option, string>
      AddUser: Ct -> User -> TaskResult<unit, string>
      SetOnboarded: Ct -> Guid -> TaskResult<unit, string>
      /// Replaces the avatar and profile link the provider last gave.
      SetProfile: Ct -> Guid -> string option -> string option -> TaskResult<unit, string>
      /// Saves the details entered on the onboarding form. Does not touch the onboarded flag.
      SetDetails: Ct -> Guid -> string -> string option -> string option -> TaskResult<unit, string> }
with
    static member InMemory() : UserRepo =
        let clean (s: string) = s.Trim().ToLowerInvariant()

        let try_get_user (_: Ct) (email: string) : TaskResult<User option, string> =
            users.Value |> List.tryFind (fun u -> clean u.Email = clean email) |> TaskResult.ok

        let try_get_user_by_id (_: Ct) (user_id: Guid) : TaskResult<User option, string> =
            users.Value |> List.tryFind (fun u -> u.Id = user_id) |> TaskResult.ok

        let add_user (_: Ct) (user: User) : TaskResult<unit, string> =
            users.Value <- user :: users.Value
            TaskResult.ok ()

        let set_onboarded (_: Ct) (user_id: Guid) : TaskResult<unit, string> =
            match users.Value |> List.tryFind (fun u -> u.Id = user_id) with
            | None -> TaskResult.error "No such user."
            | Some _ ->
                users.Value <- users.Value |> List.map (fun u -> if u.Id = user_id then { u with Onboarded = true } else u)
                TaskResult.ok ()

        let set_profile (_: Ct) (user_id: Guid) (avatar: string option) (profile: string option) : TaskResult<unit, string> =
            match users.Value |> List.tryFind (fun u -> u.Id = user_id) with
            | None -> TaskResult.error "No such user."
            | Some _ ->
                users.Value <-
                    users.Value
                    |> List.map (fun u ->
                        if u.Id = user_id then { u with AvatarUrl = avatar; ProfileUrl = profile } else u)
                TaskResult.ok ()

        let set_details (_: Ct) (user_id: Guid) (full_name: string) (portfolio: string option) (linked_in: string option) : TaskResult<unit, string> =
            match users.Value |> List.tryFind (fun u -> u.Id = user_id) with
            | None -> TaskResult.error "No such user."
            | Some _ ->
                users.Value <-
                    users.Value
                    |> List.map (fun u ->
                        if u.Id = user_id then { u with FirstName = full_name; Portfolio = portfolio; LinkedIn = linked_in } else u)
                TaskResult.ok ()

        { TryGetUser = try_get_user
          TryGetUserById = try_get_user_by_id
          AddUser = add_user
          SetOnboarded = set_onboarded
          SetProfile = set_profile
          SetDetails = set_details }

type ResumeRepo =
    { GetContact: Ct -> Guid -> Contact Task
      GetCurrent: Ct -> Resume Task }
with
    /// The contact is per user, read from `users`. The resume body is still the shared sample for now.
    static member InMemory(users: UserRepo) : ResumeRepo =
        /// The contact printed on a user's CV and cover letter, from their sign-in and onboarding details.
        /// Links drop the scheme, as the sample contact did: `linkedin.com/in/…`.
        let contact_of (user: User) : Contact =
            let links =
                [ user.Portfolio; user.LinkedIn; user.ProfileUrl ]
                |> List.choose id
                |> List.map (fun url -> url.Replace("https://", "").TrimEnd('/'))
                |> List.distinct
            { Name = user.FirstName
              Email = user.Email
              Phone = None
              Location = None
              Links = links }
        { GetContact =
            fun ct owner ->
                task {
                    match! users.TryGetUserById ct owner with
                    | Ok (Some user) -> return contact_of user
                    | _ -> return failwith "No such user."
                }
          GetCurrent = fun _ -> Task.FromResult Samples.resume }

/// One ATS report per run, saved by the pipeline and read by the review page.
type AtsRepo =
    { Save: Ct -> Guid -> AtsReport -> Task
      TryGet: Ct -> Guid -> AtsReport option Task }
with
    static member InMemory() : AtsRepo =
        // runs finish on their own threads
        let reports = ConcurrentDictionary<Guid, AtsReport>()
        { Save =
            fun _ id report ->
                reports[id] <- report
                Task.CompletedTask
          TryGet =
            fun _ id ->
                match reports.TryGetValue id with
                | true, report -> Task.FromResult(Some report)
                | _ -> Task.FromResult None }

type TailorRepo =
    { AddRun: Ct -> Guid -> TailorRun -> Task
      /// The run with this id, if the owner started it. Args: ct, owner, id.
      TryGetRun: Ct -> Guid -> Guid -> TailorRun option Task
      /// The owner's runs, newest first.
      ListRuns: Ct -> Guid -> TailorRun list Task
      SaveDocuments: Ct -> Guid -> TailoredDocs -> Task
      /// Saves a hand edit, keeping the generated documents the first time so the edit can be reverted.
      SaveEdit: Ct -> Guid -> TailoredDocs -> Task
      /// The generated documents of a run that has been edited.
      TryGetOriginal: Ct -> Guid -> TailoredDocs option Task
      /// When a hand edit last changed the letter; None while it reads as generated.
      TryGetEditedAt: Ct -> Guid -> DateTimeOffset option Task
      SaveEvents: Ct -> Guid -> TailorEvent list -> Task }
with
    static member InMemory() : TailorRepo =
        let replace (id: Guid) (update: TailorRun -> TailorRun) =
            runs.Value <-
                runs.Value
                |> List.map (fun item -> if item.Id = id then update item else item)
        let owned_by (owner: Guid) (id: Guid) =
            match run_owners.TryGetValue id with
            | true, found -> found = owner
            | _ -> false
        let add_run (_: Ct) (owner: Guid) (run: TailorRun) : Task =
            runs.Value <- run :: (runs.Value |> List.filter (fun item -> item.Id <> run.Id))
            run_owners[run.Id] <- owner
            Task.CompletedTask
        let try_get_run (_: Ct) (owner: Guid) (id: Guid) : TailorRun option Task =
            runs.Value
            |> List.tryFind (fun item -> item.Id = id && owned_by owner id)
            |> Task.FromResult
        let list_runs (_: Ct) (owner: Guid) : TailorRun list Task =
            runs.Value |> List.filter (fun item -> owned_by owner item.Id) |> Task.FromResult
        let save_documents (_: Ct) (id: Guid) (docs: TailoredDocs) : Task =
            replace id (fun item -> { item with Docs = Some docs })
            Task.CompletedTask
        let mutable originals: Map<Guid, TailoredDocs> = Map.empty
        let mutable edited_at: Map<Guid, DateTimeOffset> = Map.empty
        let save_edit (_: Ct) (id: Guid) (docs: TailoredDocs) : Task =
            let cover_text (docs: TailoredDocs) = docs.Cover |> Option.map _.Text
            match runs.Value |> List.tryFind (fun item -> item.Id = id) |> Option.bind _.Docs with
            | Some current ->
                if not (originals.ContainsKey id) then originals <- originals.Add(id, current)
                // Recompiling without a change keeps the earlier time; going back to the generated text clears it.
                if cover_text docs = cover_text originals[id] then edited_at <- edited_at.Remove id
                elif cover_text docs <> cover_text current then edited_at <- edited_at.Add(id, DateTimeOffset.UtcNow)
            | None -> ()
            replace id (fun item -> { item with Docs = Some docs })
            Task.CompletedTask
        let try_get_original (_: Ct) (id: Guid) : TailoredDocs option Task =
            Task.FromResult (originals.TryFind id)
        let try_get_edited_at (_: Ct) (id: Guid) : DateTimeOffset option Task =
            Task.FromResult (edited_at.TryFind id)
        let save_events (_: Ct) (id: Guid) (events: TailorEvent list) : Task =
            replace id (fun item -> { item with Events = events })
            Task.CompletedTask
        { AddRun = add_run
          TryGetRun = try_get_run
          ListRuns = list_runs
          SaveDocuments = save_documents
          SaveEdit = save_edit
          TryGetOriginal = try_get_original
          TryGetEditedAt = try_get_edited_at
          SaveEvents = save_events }
