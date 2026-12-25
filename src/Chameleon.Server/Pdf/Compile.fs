module Chameleon.Server.Pdf.Compile

open System
open System.Diagnostics
open System.IO

open Chameleon.Server.Pdf.Dir

type PdfLog =
    | Info of message: string
    | Error of message: string

let private emit (on_log: PdfLog -> unit) (entry: PdfLog) =
    try
        on_log entry
    with _ ->
        ()

/// The program to run. An empty `tex_bin` means latexmk is on PATH.
let private latexmk_exe (tex_bin: string) : string =
    if String.IsNullOrEmpty tex_bin then "latexmk"
    elif OperatingSystem.IsWindows() then Path.Combine(tex_bin, "latexmk.exe")
    else Path.Combine(tex_bin, "latexmk")

let private run_latexmk (tex_bin: string) (on_log: PdfLog -> unit) (work_dir: string) (stem: string) =
    let psi = ProcessStartInfo()
    psi.FileName <- latexmk_exe tex_bin
    psi.Arguments <- sprintf "-pdf -interaction=nonstopmode -halt-on-error %s.tex" stem
    psi.WorkingDirectory <- work_dir
    psi.UseShellExecute <- false
    psi.CreateNoWindow <- true
    psi.RedirectStandardOutput <- true
    psi.RedirectStandardError <- true
    psi.RedirectStandardInput <- true
    let path_env = Environment.GetEnvironmentVariable("PATH")
    if not (String.IsNullOrEmpty tex_bin) then
        psi.Environment["PATH"] <- tex_bin + string Path.PathSeparator + path_env
    let proc = Process.Start(psi)
    proc.OutputDataReceived.Add(fun args ->
        if not (isNull args.Data) then
            emit on_log (Info args.Data))
    proc.ErrorDataReceived.Add(fun args ->
        if not (isNull args.Data) then
            emit on_log (Error args.Data))
    proc.BeginOutputReadLine()
    proc.BeginErrorReadLine()
    proc.StandardInput.Close()
    if not (proc.WaitForExit(60000)) then
        proc.Kill(true)
        failwithf "latexmk timed out in %s" work_dir
    proc.WaitForExit()
    if proc.ExitCode <> 0 then
        failwithf "latexmk failed with exit code %d in %s" proc.ExitCode work_dir

let public compile
        (tex_bin: string)
        (on_log: PdfLog -> unit)
        (dir: LatexGenDir)
        (stem: string)
        (pdf_path: string)
        (tex: string)
        : string =
    Directory.CreateDirectory(dir.WorkDir) |> ignore
    let tex_name = stem + ".tex"
    File.WriteAllText(Path.Combine(dir.WorkDir, tex_name), tex)
    try
        run_latexmk tex_bin on_log dir.WorkDir stem
        let pdf_src = Path.Combine(dir.WorkDir, stem + ".pdf")
        if not (File.Exists pdf_src) then
            failwithf "latexmk produced no PDF in %s" dir.WorkDir
        let tex_dst = Path.ChangeExtension(pdf_path, ".tex")
        Directory.CreateDirectory(Path.GetDirectoryName pdf_path) |> ignore
        File.Copy(Path.Combine(dir.WorkDir, tex_name), tex_dst, true)
        File.Copy(pdf_src, pdf_path, true)
        pdf_path
    with _ ->
        eprintfn "kept work dir %s" dir.WorkDir
        reraise ()
