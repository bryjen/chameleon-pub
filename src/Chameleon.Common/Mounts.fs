namespace Chameleon.Common

open System
open Thoth.Json.Core
open Thoth.Json.Core.Auto
open Chameleon.Common.Types

/// <summary>
/// DU type of "registered" components able to be "dispatched" by the server and received by the client-side code.
/// </summary>
/// <remarks>
/// <ul>
/// <li>
/// On the <b>server</b>, it places a placeholder element to be mounted to, as well as the component's initial
/// serialized state. On the <b>client</b>, it is responsible for finding that state and initial state, deserialize it,
/// then properly mount the component itself.
/// </li>
/// <li>
/// It is worth remembering that this type is more of a "descriptor", as it only helps communicate what client-side
/// components the server wants registered, along with its data.
/// </li>
/// </ul>
/// </remarks>
/// One row in a client select or combobox. Groups contain value/label pairs.
type SelectMenuEntry =
    | Item of value: string * label: string
    | Group of label: string * items: (string * string) list

type SelectMenuKind =
    | Select
    | Combobox

type SelectMenuSpec = {
    Name: string
    Placeholder: string
    Value: string option
    Entries: SelectMenuEntry list
    Kind: SelectMenuKind
    /// (value, inline SVG) for rows that show an icon. The markup is injected as is: server constants only.
    Icons: (string * string) list
}

type OverlaySide =
    | Top
    | Right
    | Bottom
    | Left

type OverlayKind =
    | Tooltip
    | HoverCard
    | Dialog
    | AlertDialog
    | Sheet of OverlaySide
    | Drawer of OverlaySide
    | Menu

type OverlayItem = {
    Label: string
    Attrs: (string * string) list
}

type OverlaySpec = {
    Title: string option
    Kind: OverlayKind
    Items: OverlayItem list
}

type Component =
    | Counter
    | TailorJob of jobId: Guid * config: TailorConfig
    | SelectMenu of SelectMenuSpec
    | Overlay of OverlaySpec
    | CoverEditor of runId: Guid * text: string
    | AtsPanel of AtsReport
    | DetectorPanel of DetectorReport

module Mounts =
    /// Standardized name of the attribute carrying a serialized <c>Component</c> on the element it is to be mounted into.
    let attr_name = "data-mount"

module Codecs =
    // rmr concrete types only, fable can't reliably encode/decode for a generic `T`
    let componentEncoder : Encoder<Component> = Encode.Auto.generateEncoder<Component>()
    let componentDecoder : Decoder<Component> = Decode.Auto.generateDecoder<Component>()
    let tailorEventEncoder : Encoder<TailorEvent> = Encode.Auto.generateEncoder<TailorEvent>()
    let tailorEventDecoder : Decoder<TailorEvent> = Decode.Auto.generateDecoder<TailorEvent>()
