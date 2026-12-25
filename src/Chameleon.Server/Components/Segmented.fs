/// A few-way setting that looks like the tabs and posts like any form field: each segment is a native radio,
/// so submit, `type="reset"`, arrow keys and `<fieldset disabled>` work with no script. CSS places the pill
/// and picks the hint from the checked radio (`[data-slot="segmented"]` in styles.css). Two to four segments.
module Chameleon.Server.Components.Segmented

open Giraffe.ViewEngine

type Segment =
    { Value: string
      Label: string
      Hint: string }

/// `selected` is rendered as the `checked` attribute, so it is also what a form reset goes back to.
let public control (name: string) (label: string) (selected: string) (segments: Segment list) : XmlNode =
    div [ attr "data-slot" "segmented"; _class "flex flex-col gap-2" ] [
        p [ _id $"{name}-label"; _class "text-sm text-foreground" ] [ encodedText label ]
        div [ attr "data-slot" "segmented-track"
              attr "role" "radiogroup"
              attr "aria-labelledby" $"{name}-label"
              attr "style" $"--segments:{segments.Length}" ] [
            span [ attr "data-slot" "segmented-indicator"; attr "aria-hidden" "true" ] []
            for segment in segments do
                Giraffe.ViewEngine.HtmlElements.label [ attr "data-slot" "segmented-item" ] [
                    input [ _type "radio"
                            _name name
                            _value segment.Value
                            _class "sr-only"
                            attr "aria-describedby" $"{name}-{segment.Value}-hint"
                            if segment.Value = selected then attr "checked" "checked" ]
                    encodedText segment.Label
                ]
        ]
        div [] [
            for segment in segments do
                p [ _id $"{name}-{segment.Value}-hint"
                    attr "data-slot" "segmented-hint"
                    _class "text-xs text-muted-foreground" ] [ encodedText segment.Hint ]
        ]
    ]
