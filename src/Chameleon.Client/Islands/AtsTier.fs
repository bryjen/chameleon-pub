/// The colour an ATS score is shown in: green from 80, amber from 70, red below.
/// Whole class names, so Tailwind finds them.
[<RequireQualifiedAccess>]
module Chameleon.Client.AtsTier

let text (score: int) =
    if score >= 80 then "text-green-500"
    elif score >= 70 then "text-amber-400"
    else "text-red-400"

let fill (score: int) =
    if score >= 80 then "bg-green-500"
    elif score >= 70 then "bg-amber-400"
    else "bg-red-400"

let stroke (score: int) =
    if score >= 80 then "stroke-green-500"
    elif score >= 70 then "stroke-amber-400"
    else "stroke-red-400"
