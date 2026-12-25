namespace Chameleon.Server.Components

module Breadcrumb =

    open Giraffe.ViewEngine
    open Classes

    let public breadcrumb (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        nav (attrs "" [ attr "aria-label" "breadcrumb"; attr "data-slot" "breadcrumb" ] extra) children

    let public breadcrumb_list (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        ol (
            attrs
                "flex flex-wrap items-center gap-1.5 text-sm break-words text-muted-foreground sm:gap-2.5"
                [ attr "data-slot" "breadcrumb-list" ]
                extra
        ) children

    let public breadcrumb_item (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        li (attrs "inline-flex items-center gap-1.5" [ attr "data-slot" "breadcrumb-item" ] extra) children

    let public breadcrumb_link (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        a (
            attrs
                "transition-colors hover:text-foreground"
                [ attr "data-slot" "breadcrumb-link" ]
                extra
        ) children

    let public breadcrumb_page (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        span (
            attrs
                "font-normal text-foreground"
                [ attr "data-slot" "breadcrumb-page"
                  attr "role" "link"
                  attr "aria-disabled" "true"
                  attr "aria-current" "page" ]
                extra
        ) children

    let public breadcrumb_separator (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        let nodes =
            match children with
            | [] -> [ encodedText "/" ]
            | nodes -> nodes
        li (
            attrs
                "[&>svg]:size-3.5"
                [ attr "data-slot" "breadcrumb-separator"
                  attr "role" "presentation"
                  attr "aria-hidden" "true" ]
                extra
        ) nodes

    let public breadcrumb_ellipsis (extra: XmlAttribute list) : XmlNode =
        span (
            attrs
                "flex size-9 items-center justify-center"
                [ attr "data-slot" "breadcrumb-ellipsis"
                  attr "role" "presentation"
                  attr "aria-hidden" "true" ]
                extra
        ) [
            encodedText "..."
            span [ _class "sr-only" ] [ encodedText "More" ]
        ]

module Pagination =

    open Giraffe.ViewEngine
    open Button
    open Classes

    let public pagination (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        nav (
            attrs
                "mx-auto flex w-full justify-center"
                [ attr "role" "navigation"
                  attr "aria-label" "pagination"
                  attr "data-slot" "pagination" ]
                extra
        ) children

    let public pagination_content (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        ul (attrs "flex flex-row items-center gap-1" [ attr "data-slot" "pagination-content" ] extra) children

    let public pagination_item (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        li (attrs "" [ attr "data-slot" "pagination-item" ] extra) children

    let public pagination_link (active: bool) (size: Size) (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        let variant = if active then Outline else Ghost
        let current = if active then [ attr "aria-current" "page" ] else []
        a (
            attrs
                (classes variant size)
                ([ attr "data-slot" "pagination-link"
                   attr "data-active" (if active then "true" else "false") ]
                 @ current)
                extra
        ) children

    let public pagination_previous (extra: XmlAttribute list) : XmlNode =
        pagination_link false Size.Default (attr "aria-label" "Go to previous page" :: extra) [
            span [ _class "px-2.5 sm:pl-2.5" ] [ encodedText "Previous" ]
        ]

    let public pagination_next (extra: XmlAttribute list) : XmlNode =
        pagination_link false Size.Default (attr "aria-label" "Go to next page" :: extra) [
            span [ _class "px-2.5 sm:pr-2.5" ] [ encodedText "Next" ]
        ]

    let public pagination_ellipsis (extra: XmlAttribute list) : XmlNode =
        span (
            attrs
                "flex size-9 items-center justify-center"
                [ attr "aria-hidden" "true"
                  attr "data-slot" "pagination-ellipsis" ]
                extra
        ) [
            encodedText "..."
            span [ _class "sr-only" ] [ encodedText "More pages" ]
        ]

module Tabs =

    open Giraffe.ViewEngine
    open Classes

    type Variant =
        | Default
        | Line

    type Orientation =
        | Horizontal
        | Vertical

    let private list_class (variant: Variant) =
        let look =
            match variant with
            | Default -> "bg-muted"
            | Line -> "gap-1 bg-transparent"
        "group/tabs-list relative inline-flex w-fit items-center justify-center rounded-lg p-[3px] text-muted-foreground group-data-[orientation=horizontal]/tabs:h-9 group-data-[orientation=vertical]/tabs:h-fit group-data-[orientation=vertical]/tabs:flex-col data-[variant=line]:rounded-none "
        + look

    let private variant_name (variant: Variant) =
        match variant with
        | Default -> "default"
        | Line -> "line"

    let private orientation_name (orientation: Orientation) =
        match orientation with
        | Horizontal -> "horizontal"
        | Vertical -> "vertical"

    /// Focus is on the radio, so the ring uses <c>has-[:focus-visible]</c>. Active fill is cleared in CSS once the indicator has been measured.
    let private trigger_class =
        "relative z-10 inline-flex h-[calc(100%-1px)] flex-1 cursor-pointer items-center justify-center gap-1.5 rounded-md border border-transparent px-2 py-1 text-sm font-medium whitespace-nowrap text-foreground/60 transition-all group-data-[orientation=vertical]/tabs:w-full group-data-[orientation=vertical]/tabs:justify-start hover:text-foreground has-[:focus-visible]:border-ring has-[:focus-visible]:ring-[3px] has-[:focus-visible]:ring-ring/50 has-[:focus-visible]:outline-1 has-[:focus-visible]:outline-ring has-[:disabled]:pointer-events-none has-[:disabled]:opacity-50 group-data-[variant=default]/tabs-list:has-[:checked]:shadow-sm group-data-[variant=line]/tabs-list:has-[:checked]:shadow-none dark:text-muted-foreground dark:hover:text-foreground [&_svg]:pointer-events-none [&_svg]:shrink-0 [&_svg:not([class*='size-'])]:size-4 group-data-[variant=line]/tabs-list:bg-transparent group-data-[variant=line]/tabs-list:has-[:checked]:bg-transparent dark:group-data-[variant=line]/tabs-list:has-[:checked]:border-transparent dark:group-data-[variant=line]/tabs-list:has-[:checked]:bg-transparent has-[:checked]:bg-background has-[:checked]:text-foreground dark:has-[:checked]:border-input dark:has-[:checked]:bg-input/30 dark:has-[:checked]:text-foreground after:absolute after:bg-foreground after:opacity-0 after:transition-opacity group-data-[orientation=horizontal]/tabs:after:inset-x-0 group-data-[orientation=horizontal]/tabs:after:bottom-[-5px] group-data-[orientation=horizontal]/tabs:after:h-0.5 group-data-[orientation=vertical]/tabs:after:inset-y-0 group-data-[orientation=vertical]/tabs:after:-right-1 group-data-[orientation=vertical]/tabs:after:w-0.5 group-data-[variant=line]/tabs-list:has-[:checked]:after:opacity-100"

    let private css_string (value: string) =
        value
            .Replace("\\", "\\\\")
            .Replace("\"", "\\\"")
            .Replace("<", "\\3c ")
            .Replace("\r", "")
            .Replace("\n", "")

    /// One pill (or line) for the list. Its box is measured from the checked trigger so it can slide.
    let private indicator_script =
        script [] [
            rawText """
(function () {
  var bind = function (list) {
    if (!list || list.getAttribute('data-tabs-bound') === 'true') return;
    var indicator = list.querySelector('[data-slot="tabs-indicator"]');
    if (!indicator) return;
    list.setAttribute('data-tabs-bound', 'true');
    var place = function (animate) {
      var input = list.querySelector('[data-slot="tabs-trigger-input"]:checked');
      if (!input) return;
      var trigger = input.closest('[data-slot="tabs-trigger"]');
      if (!trigger) return;
      var listRect = list.getBoundingClientRect();
      var rect = trigger.getBoundingClientRect();
      var line = list.getAttribute('data-variant') === 'line';
      var root = list.closest('[data-slot="tabs"]');
      var vertical = root && root.getAttribute('data-orientation') === 'vertical';
      var x, y, w, h;
      if (line && vertical) {
        w = 2;
        h = rect.height;
        x = rect.right - listRect.left + 2;
        y = rect.top - listRect.top;
      } else if (line) {
        w = rect.width;
        h = 2;
        x = rect.left - listRect.left;
        y = rect.bottom - listRect.top + 3;
      } else {
        w = rect.width;
        h = rect.height;
        x = rect.left - listRect.left;
        y = rect.top - listRect.top;
      }
      if (!animate) indicator.style.transition = 'none';
      indicator.style.width = w + 'px';
      indicator.style.height = h + 'px';
      indicator.style.transform = 'translate(' + x + 'px,' + y + 'px)';
      if (!animate) {
        indicator.offsetWidth;
        indicator.style.transition = '';
      }
    };
    place(false);
    list.addEventListener('change', function () { place(true); });
    if (window.ResizeObserver) new ResizeObserver(function () { place(false); }).observe(list);
    if (document.fonts && document.fonts.ready) document.fonts.ready.then(function () { place(false); });
  };
  bind(document.currentScript && document.currentScript.parentElement);
  if (!window.__langappTabs) {
    window.__langappTabs = true;
    document.addEventListener('htmx:afterSwap', function (event) {
      var root = event.target;
      if (!root || !root.querySelectorAll) return;
      if (root.matches && root.matches('[data-slot="tabs-list"]')) bind(root);
      root.querySelectorAll('[data-slot="tabs-list"]').forEach(bind);
    });
  }
  if (document.currentScript) document.currentScript.remove();
})();
"""
        ]

    let public tabs (orientation: Orientation) (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        div (
            attrs
                "group/tabs flex gap-2 data-[orientation=horizontal]:flex-col"
                [ attr "data-slot" "tabs"
                  attr "data-orientation" (orientation_name orientation) ]
                extra
        ) children

    let public tabs_list (variant: Variant) (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        div (
            attrs
                (list_class variant)
                [ attr "data-slot" "tabs-list"
                  attr "data-variant" (variant_name variant)
                  attr "role" "tablist" ]
                extra
        ) (
            span (
                attrs "" [ attr "data-slot" "tabs-indicator"; attr "aria-hidden" "true" ] []
            ) []
            :: children
            @ [ indicator_script ]
        )

    let public tabs_trigger (group_name: string) (value: string) (selected: bool) (extra: XmlAttribute list) (label_nodes: XmlNode list) : XmlNode =
        let selected_attr = if selected then [ attr "checked" "checked" ] else []
        Giraffe.ViewEngine.HtmlElements.label (
            attrs trigger_class [ attr "data-slot" "tabs-trigger" ] extra
        ) [
            Giraffe.ViewEngine.HtmlElements.input (
                [ _type "radio"
                  _name group_name
                  _value value
                  _class "sr-only"
                  attr "data-slot" "tabs-trigger-input" ]
                @ selected_attr
            )
            yield! label_nodes
        ]

    /// Panel for <c>value</c>. It sits in the tabs column, shown while that radio is checked.
    let public tabs_content (group_name: string) (value: string) (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        let group = css_string group_name
        let panel = css_string value
        let rule =
            $"""[data-slot="tabs"]:has([data-slot="tabs-trigger-input"][name="{group}"][value="{panel}"]:checked) [data-slot="tabs-content"][data-tabs-for="{group}"][data-value="{panel}"]{{display:block}}"""
        div (
            attrs
                "flex-1 outline-none"
                [ attr "data-slot" "tabs-content"
                  attr "data-tabs-for" group_name
                  attr "data-value" value
                  attr "role" "tabpanel" ]
                extra
        ) [
            tag "style" [] [ rawText rule ]
            yield! children
        ]
