import { useMemo, useRef } from "react"
import { EditorContent, useEditor } from "@tiptap/react"
import { Document } from "@tiptap/extension-document"
import { Paragraph } from "@tiptap/extension-paragraph"
import { Text } from "@tiptap/extension-text"
import { UndoRedo } from "@tiptap/extensions"

import { Vim } from "@/lib/vim/vim.js"

// Plain text only: paragraphs and nothing that could add marks or markdown rules.
const plain = [Document, Paragraph, Text, UndoRedo]

const toDoc = (text: string) => ({
    type: "doc",
    content: text.split("\n").map(line => ({
        type: "paragraph",
        content: line ? [{ type: "text", text: line }] : [],
    })),
})

type Props = {
    initialText: string
    vim: boolean
    onText: (text: string) => void
    onMode: (mode: string) => void
}

export function CoverSource({ initialText, vim, onText, onMode }: Props) {
    // Toggling Vim rebuilds the editor, since extensions cannot change on a live one. The document is carried over.
    const doc = useRef<object>(toDoc(initialText))
    const extensions = useMemo(() => (vim ? [...plain, Vim(onMode).extension] : plain), [vim])

    const editor = useEditor(
        {
            extensions,
            content: doc.current,
            editorProps: {
                attributes: { spellcheck: "true", "aria-label": "Cover letter source" },
            },
            onUpdate: ({ editor }) => {
                doc.current = editor.getJSON()
                onText(editor.getText({ blockSeparator: "\n" }))
            },
        },
        [extensions],
    )

    return <EditorContent editor={editor} className="cover-source min-h-0 flex-1 overflow-auto" />
}
