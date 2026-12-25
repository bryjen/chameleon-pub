/// Contact details taken out of a resume before it goes to a model (`routes/api/analyze/redact.ts`, `headline-name.ts`,
/// and `extractName` from `engine/parser/contact-extractor.ts`). It misses what the source misses.
module Ats.Redact

open System
open System.Text
open System.Text.RegularExpressions
open Ats.Text
open Ats.Synonyms

let private anyCase = RegexOptions.IgnoreCase ||| RegexOptions.CultureInvariant

// .NET has no `\p{Script=...}`: these are the code points JavaScript gives each script
let private latin = @"\u0041-\u005A\u0061-\u007A\u00AA\u00BA\u00C0-\u00D6\u00D8-\u00F6\u00F8-\u02B8\u02E0-\u02E4\u1D00-\u1D25\u1D2C-\u1D5C\u1D62-\u1D65\u1D6B-\u1D77\u1D79-\u1DBE\u1E00-\u1EFF\u2071\u207F\u2090-\u209C\u212A-\u212B\u2132\u214E\u2160-\u2188\u2C60-\u2C7F\uA722-\uA787\uA78B-\uA7DC\uA7F1-\uA7FF\uAB30-\uAB5A\uAB5C-\uAB64\uAB66-\uAB69\uFB00-\uFB06\uFF21-\uFF3A\uFF41-\uFF5A"
let private han = @"\u2E80-\u2E99\u2E9B-\u2EF3\u2F00-\u2FD5\u3005\u3007\u3021-\u3029\u3038-\u303B\u3400-\u4DBF\u4E00-\u9FFF\uF900-\uFA6D\uFA70-\uFAD9"
// one Han character, the ideographs beyond the first plane included
let private hanChar = $@"(?:[{han}]|[\uD840-\uD87F][\uDC00-\uDFFF])"

let private space = $"[{jsSpace}]"
// JavaScript's `\S`
let private solid = $"[^{jsSpace}]"

// ---------------------------------------------------------------------------------------------
// Addresses and numbers
// ---------------------------------------------------------------------------------------------

// takes each run whole even without an '@', since retrying from every character is quadratic
let private email =
    Regex($@"([{latin}\p{{M}}0-9._%%+-]+)(@[{latin}\p{{M}}0-9.-]+\.[{latin}]{{2,}})?")

let private profileUrl =
    Regex(
        $@"(?:https?://)?(?:www\.)?(linkedin|github)\.com/(?:(?:mwlite/)?in/|pub/)?([A-Za-z0-9_%%{latin}\p{{M}}-]+)/?",
        anyCase
    )

let private url = Regex($@"(?:https?://|{wordStart}www\.)[^{jsSpace})>\]]+", anyCase)
// a leading + is a strong enough signal to take any 8-15 digit run; the lookbehind spares "C++17"
let private intlPhone = Regex($@"(?<![A-Za-z0-9_+])\+[0-9][0-9{jsSpace}().-]{{6,18}}[0-9]")
// ten digits with optional separators, so date ranges, years and metrics are left alone
let private phone =
    Regex($@"(?:{wordStart}1[{jsSpace}.-]?)?\(?{wordStart}[0-9]{{3}}\)?[{jsSpace}.-]?[0-9]{{3}}[{jsSpace}.-]?[0-9]{{4}}{wordEnd}")

// headings and titles the name heuristic would otherwise take for a two-word name
let private notAName =
    Regex(
        $"{wordStart}(resume|curriculum|vitae|cv|engineer|developer|manager|analyst|designer|consultant|specialist|scientist|intern|summary|profile|objective|experience|education|skills|contact){wordEnd}",
        anyCase
    )

// ---------------------------------------------------------------------------------------------
// The name on the first lines
// ---------------------------------------------------------------------------------------------

let private plainEmail = Regex(@"[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,}")
let private plainPhone =
    Regex($@"(?:\+?1[-.{jsSpace}]?)?(?:\(?[0-9]{{3}}\)?[-.{jsSpace}]?)?[0-9]{{3}}[-.{jsSpace}]?[0-9]{{4}}")
let private webAddress = Regex("https?://")
let private profileSite = Regex("linkedin|github", anyCase)
let private spaces = Regex($"{space}+")
let private alphabetic = Regex(@"^[a-zA-Z][a-zA-Z.\-']*\z")

/// The first of the top five lines that reads as two to five words of plain letters.
let extractName (lines: string list) : string option =
    lines
    |> List.truncate 5
    |> List.tryPick (fun line ->
        let trimmed = jsTrim line
        if
            trimmed.Length = 0
            || trimmed.Length > 50
            || plainEmail.IsMatch trimmed
            || plainPhone.IsMatch trimmed
            || webAddress.IsMatch trimmed
            || profileSite.IsMatch trimmed
        then
            None
        else
            let words = spaces.Split trimmed
            if words.Length >= 2 && words.Length <= 5 && words |> Array.forall alphabetic.IsMatch then Some trimmed
            else None)

// ---------------------------------------------------------------------------------------------
// The name in a headline, such as "José García, PhD" or "Jane Doe | Toronto, ON"
// ---------------------------------------------------------------------------------------------

// The match is replaced across the whole resume, so anything doubtful gives None: losing a skill or a job title from
// the scored text is worse than missing a name.

let private credential =
    @"(?:ph\.?SP?d|ed\.?d|psy\.?d|pharm\.?d|m\.?d|j\.?d|dds|dmd|dvm|dnp|mba|mph|msn|bsn|m\.?sc|b\.?sc|m\.?eng|b\.?eng|ll\.?[bm]|rn|lpn|np|cpa|cfa|cma|acca|cfp|pmp|cissp|cisa|shrm-s?cp|s?phr|esq|p\.?SP?eng|pe|eit|jr|sr|i{2,3}|iv)".Replace("SP", space)
    + wordEnd + @"\.?"

let private pronouns = $@"(?:she|he|they){space}*/{space}*(?:her|him|them|they)"
let private contact =
    $@"(?:{solid}+@|\+[0-9]|\(?[0-9]{{3}}\)?[{jsSpace}.-]?[0-9]{{3}}|https?:|www\.|linkedin|github)"
let private separators = "|•●▪■◆·∙⋅◦,;(–—"

// what may follow a name on its line. everything before it is the candidate
let private breakAt =
    Regex($@"[{separators}\t]|{space}-{space}|{space}{pronouns}|{space}{contact}", anyCase)
let private nameDetail =
    Regex($@"^[{jsSpace}{separators}-]*(?:\z|{credential}|{pronouns}|{contact})", anyCase)
let private trailingCredentials = Regex($@"(?:{space}+{credential})+\z", anyCase)
let private honorific = Regex($@"^(?:dr|mr|mrs|ms|prof|professor)\.?{space}+", anyCase)
// "San Francisco - CA" is a place and "Northwind | Jan 2020 - Present" is an employer
let private placeOrDates =
    Regex(
        $@"^[^A-Za-z0-9_]*[A-Z]{{2,3}}{wordEnd}[^A-Za-z0-9_]*(?:\z|[A-Z]?[0-9]|USA?{wordEnd}|CANADA)|(?<![0-9][{jsSpace}.-]?){wordStart}(?:19|20)[0-9][0-9]{wordEnd}"
    )

let private particle =
    Regex(@"^(?:de|da|do|dos|das|di|del|della|du|den|der|van|von|bin|binti|ibn|al|el|la|le|ter|y|e)\z")
let private nameWord = Regex(@"^\p{Lu}[\p{L}\p{M}.'’-]*\z")

// han names have no case or spaces to go by, so they must open with a common surname
let private hanName = Regex($"^[王李张張刘劉陈陳杨楊黄黃赵趙吴吳周徐孙孫马馬朱胡郭何高林罗羅郑鄭梁谢謝宋唐许許韩韓邓鄧冯馮曹程彭曾肖蕭田董潘袁蔡蒋蔣余杜叶葉魏苏蘇吕呂丁任卢盧姚沈钟鍾姜崔谭譚陆陸范汪廖贾賈夏付方邹鄒熊孟秦邱侯尹薛闫閻段雷陶贺賀顾顧毛郝龚龔邵钱錢严嚴赖賴戴莫汤湯]{space}?{hanChar}{{1,2}}\\z")
let private hanNotName = Regex("[州市省县縣员員师師序级級业業中管融问問]")

let private knownSkills =
    [ for domain, names in Ats.Taxonomy.skills do
        yield domain
        yield! names ]

let private skillPhrases : Set<string> = set (knownSkills @ List.concat groups)
let private notNameSuffix = Regex(@"(?:tion|sion|ment|ics|logy|ware|ship|ness|istry)s?\z")
let private lowerWord = Regex("[a-z]{3,}")

// job titles, section headings, skills, employers and places, one word of which rules a name out
let private listedWords = """    abogado about academica academicas academique accountant accountants activities actuary addis
    additional adjuster administrator adviser advisor africa agency agent agile aid airlines
    amazon ambassador america american analyst angaben apache apprentice arbor architect army
    artificial artist assistant associate associates attendant attorney auditor ausbildung
    australia auto aviv awards background bank barista bartender baton beach berufliche bi big
    billing blockchain blood boca bookkeeper british broker bros brothers buenos buy california
    canada canadian candidate cape career caregiver caretaker cashier center centre certified
    chartered chef chief china church cisco city ciudad cleaning clerk cles clinic club coach
    coding college colorado columbia company competences competencias competencies competenze
    comptable computing concepts consultant consultants consulting contact contador contractor
    controller coordinator copywriter core corp council counsellor counselor county coursework
    cover creative credentials crew criminal critical curator cv cyber dados daten datos dc
    delivery dentist depot deputy des desarrollador desenvolvedor designer details developer
    developpeur dhabi directeur director disenador disenadora dispatcher district docker donnees
    drawing driver drupal east ecole economist editing editor educacao educacion educator
    electrical electrician electronic electronico embedded emotional enfermera engenheiro engineer
    engineering enterprises entrepreneur esperienza estimator etudiant europe evangelist examiner
    excel exchange executive experience experiences experiencia experiencias expert expertise
    express facilitator falls fargo fellow fighter finance fluent force foreign foreman forensic
    formacao formacion formazione fort founder freelance freelancer front full game generalist
    geologist gerant gerente global graduate grafico graphic great group habilidades hacker
    handling head health heavy heights helper highlights history hobbies hoja holdings home honors
    honours hospital hotel hr hygienist idiomas inc incorporated india industries infirmiere
    informacoes informatica ingenieria ingeniero ingenieur inspector installer institut institute
    instructor insurance intelligence interes intereses interests interet interets intern
    international internet interpreter investigator island islands istruzione it janeiro janitor
    java javascript jira journalist journeyman junior justice kanban keeper kenntnisse key kingdom
    knowledge kong kuala kubernetes laboral laboratories laborer labs lake lambda langues las
    laufbahn lavorativa lawyer leader lecturer letter librarian licensed licenses life limited
    line links linux llc llp los ltd lumpur machinist marketer master mechanic mechanical medico
    member mental mentor merchandiser mesa mexico midwife motors mountain multi name nanny
    national navy new node north northern nurse nursing obiettivo object objectif objective
    objetivo office officer ontario operator optician oral oriented overview owner palo paralegal
    paramedic parcours partner partners pathologist payroll perfil personal personales personliche
    personnelles pessoais pharma pharmaceuticals pharmacist pharmacy photographer physician
    physicist pilot planner plc plumber police practitioner prep president primary principal
    printing problem producer profesional professional professionale professionnelle
    professionnelles professor proficiencies proficiency profile profissional programmer project
    projects proyectos psychologist puerto python qa quantitative quantum quebec rapids reading
    real realtor recent receptionist recruiter references registered registrar relevant remote
    repair representative researcher resident restaurant resume rica rio roofer sachs saint
    salesforce salesperson salt san santa santo sao sap school schulische scientist scotia
    scripting scrum search secretary selected senior service services skill skills societe solving
    south southern speaking specialist spoken sprachen springs stack staff states statistician
    strengths structural studios stylist summary superintendent superior supervisor support
    surgeon surveyor tableau teacher teaching team teamwork tech technical technician technique
    techniques technologies tecnica tecnicas tecniche tecnico teller temporary tester texas
    therapist thinking time tools toronto trader traders trainee trainer translator truck trust
    tutor typescript ui undergraduate underwriter unit united universidad universidade universitat
    universite university unix upper ux valley vegas ventures verbal veterinarian vice video
    virtual vitae voice volunteer waiter waitress welder western wireless word wordpress work
    worker writer york информация образование опыт резюме
    """

let private notNameWords : Set<string> =
    set
        [ // "machine", "learning", "supply", "chain" and so on, from the skills the scorer knows
          for skill in knownSkills do
              if skill.Contains ' ' then
                  for word in lowerWord.Matches skill -> word.Value
          yield! spaces.Split(jsTrim listedWords) ]

let private marks = Regex(@"\p{M}")
let private notLetters = Regex(@"[^\p{L}]+")

/// `handles` are the email and profile addresses in the resume, which usually hold part of the name. With
/// `detailsOnly` the line must go on to credentials, contact details or nothing at all.
let headlineName (line: string) (handles: string) (detailsOnly: bool) : string option =
    let trimmed = jsTrim line
    let headline = trimmed.Substring(0, min 120 trimmed.Length)
    let cut = breakAt.Match headline
    let head = jsTrim (if cut.Success then headline.Substring(0, cut.Index) else headline)
    let rest = headline.Substring head.Length
    let proven = nameDetail.IsMatch rest

    if detailsOnly && not proven then
        None
    else
        // after a comma or bracket it is more often a list: "Machine Learning, Python"
        let listed =
            let after = rest.TrimStart()
            after.StartsWith ',' || after.StartsWith '('
        let unlikely = not proven && (listed || placeOrDates.IsMatch rest)

        if hanName.IsMatch head then
            if unlikely || hanNotName.IsMatch head then None else Some head
        else
            let name = trailingCredentials.Replace(honorific.Replace(head, "", 1), "", 1)
            let words = spaces.Split name
            if
                name.Length > 50
                || words.Length > 5
                || (words |> Array.filter nameWord.IsMatch).Length < 2
                || not (words |> Array.forall (fun word -> nameWord.IsMatch word || particle.IsMatch word))
            then
                None
            else
                let plain = jsLower (marks.Replace(name.Normalize NormalizationForm.FormD, ""))
                let isNotName (word: string) = notNameWords.Contains word || notNameSuffix.IsMatch word

                if skillPhrases.Contains plain || (notLetters.Split plain |> Array.exists isNotName) then
                    None
                else
                    // ascii runs only, since "Müller" writes to both muller@ and mueller@
                    let keys = [ for key in lowerWord.Matches(jsLower name) -> key.Value ]
                    // no list knows every title and employer, so a doubtful headline has to match an address
                    if not proven && handles <> "" && not keys.IsEmpty then
                        if keys |> List.exists (fun key -> handles.Contains key) then Some name else None
                    elif unlikely then None
                    else Some name

// ---------------------------------------------------------------------------------------------
// The whole resume
// ---------------------------------------------------------------------------------------------

/// Emails, profile links, web addresses, phone numbers and the headline name become placeholders.
let redact (text: string) : string =
    let handles = StringBuilder()

    let collect (handle: string) (tag: string) =
        handles.Append(' ').Append(jsLower handle) |> ignore
        tag

    let out =
        email.Replace(
            text,
            MatchEvaluator(fun found ->
                if found.Groups[2].Success then collect found.Groups[1].Value "[email]" else found.Value)
        )

    let out =
        profileUrl.Replace(
            out,
            MatchEvaluator(fun found -> collect found.Groups[2].Value $"[{jsLower found.Groups[1].Value}]")
        )

    let out = url.Replace(out, "[website]")
    let out = intlPhone.Replace(out, "[phone]")
    let out = phone.Replace(out, "[phone]")

    let lines = [ for line in text.Split('\n') do if not (notAName.IsMatch line) then yield line ]
    let first = (jsTrimStart text).Split('\n')[0]

    let headline =
        headlineName first (string handles) false
        // a title line came first, so the next line has to look like nothing but a name
        |> Option.orElseWith (fun () ->
            let next = lines |> List.tryFind (fun line -> jsTrim line <> "") |> Option.defaultValue ""
            headlineName next (string handles) true)

    [ extractName lines; headline ]
    |> List.choose id
    |> List.fold (fun (result: string) name -> if name = "" then result else result.Replace(name, "[name]")) out
