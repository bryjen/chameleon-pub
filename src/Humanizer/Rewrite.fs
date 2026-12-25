/// The humanizing rewrite (`llm_rewriter.py`): one LLM call that translates into a language, removes the AI flavour
/// and keeps the length and facts of the original.
module Humanizer.Rewrite

open System.Threading
open System.Threading.Tasks
open Humanizer.Types
open Humanizer.Llm

let systemPrompt = "你是一个专业的文案改写专家,精通多语言本地化。"

/// The request. Beyond "translate, remove the AI flavour, rewrite like a person", it asks for about the same length,
/// nothing added, and English names, technical terms and numbers left as they are: at a high temperature the model
/// otherwise pads short paragraphs and invents detail.
let instruction (targetLanguage: string) (text: string) : string =
    "翻译为" + targetLanguage + "，去掉 AI 味道，拟人化改写，保持与原文相近的篇幅，"
    + "不要添加原文没有的信息，英文专有名词、技术名词和数字保持原样，只输出结果：\n" + text

/// A generous ceiling on the reply: a faithful rewrite is far below it, a runaway is cut off at it.
let tokenCap (text: string) : int =
    max 256 (int (float (Strings.codePoints text) * 1.2))

/// The previous round, for context: its input and what it produced.
type History = { Input: string; Output: string }

/// One rewrite. With `history`, the previous round goes in first as a user/assistant pair.
let rewrite (deps: Deps) (ct: CancellationToken) (llm: Resolved) (text: string) (language: string) (history: History option) : Task<string> =
    let messages =
        [ yield { Role = "system"; Content = systemPrompt }
          match history with
          | Some previous ->
              yield { Role = "user"; Content = instruction language previous.Input }
              yield { Role = "assistant"; Content = previous.Output }
          | None -> ()
          yield { Role = "user"; Content = instruction language text } ]

    let request: ChatRequest =
        { ApiKey = llm.ApiKey
          BaseUrl = llm.BaseUrl
          Model = llm.Model
          Temperature = llm.Temperature
          ExtraHeaders = llm.ExtraHeaders
          MaxTokens = Some(tokenCap text)
          Messages = messages }

    chat deps ct request
