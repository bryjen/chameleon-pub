module Chameleon.Server.Pdf.Dir

open System
open System.IO

open Chameleon.Common.Types

type LatexGenDir =
    { WorkDir: string
      CvPath: string
      CoverPath: string }

/// Paths only; touches nothing on disk. `WorkDir` is fresh each call and only matters to a compile.
let public at (out_dir: string) : LatexGenDir =
    { WorkDir = Path.Combine(Path.GetTempPath(), "chameleon-pdf-" + Guid.NewGuid().ToString("N"))
      CvPath = Path.Combine(out_dir, "resume.pdf")
      CoverPath = Path.Combine(out_dir, "cover.pdf") }

/// A run's PDFs live at `{out_root}/{run_id}`, so the id alone finds them again after a restart.
let public run_dir (out_root: string) (run_id: Guid) : string =
    Path.Combine(out_root, run_id.ToString("N"))

let public create (out_dir: string) : LatexGenDir =
    let dir = at out_dir
    Directory.CreateDirectory(dir.WorkDir) |> ignore
    Directory.CreateDirectory(out_dir) |> ignore
    dir

/// What a run's cover letter PDF is, from the run's point of view.
type CoverPdf =
    /// The run's config says Skip. Anything on disk is ignored.
    | NotRequested
    /// The config says Write, but no file is there yet.
    | Missing
    | Ready of path: string

/// The run's saved config is the source of truth. `CoverPath` is only where a file would go:
/// a stale or partial `cover.pdf` must not count when the config turned the letter off.
let public resolve_cover (config: TailorConfig) (dir: LatexGenDir) : CoverPdf =
    match config.Cover with
    | Skip -> NotRequested
    | Write _ when File.Exists dir.CoverPath -> Ready dir.CoverPath
    | Write _ -> Missing

let public release (dir: LatexGenDir) =
    if Directory.Exists dir.WorkDir then
        Directory.Delete(dir.WorkDir, true)
