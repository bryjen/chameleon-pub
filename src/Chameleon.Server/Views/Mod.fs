namespace Chameleon.Server.Views

open Giraffe.ViewEngine
open Chameleon.Common.Types
open Chameleon.Server.Views.Layout

/// Home
module Home =
    let index (auth: AuthInfo option) (contact: Contact) (runs: Layout.RunLink list) : XmlNode =
        Tailor.form auth contact runs Tailor.sample_job
