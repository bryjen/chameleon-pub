import { fileURLToPath, URL } from "node:url"
import { defineConfig } from "vite"
import tailwindcss from "@tailwindcss/vite"

export default defineConfig({
    plugins: [tailwindcss()],
    resolve: {
        alias: [
            {
                find: /^@\//,
                replacement: fileURLToPath(new URL("./", import.meta.url)).replace(/\\/g, "/") + "/",
            },
        ],
    },
    build: {
        // CSS is emitted next to app.js, so emptyOutDir clears both together.
        outDir: "../Chameleon.Server/WebRoot/js",
        emptyOutDir: true,
        rollupOptions: {
            input: {
                app: ".fable-out/Main.js",
                styles: "styles.css"
            },
            output: {
                entryFileNames: "[name].js",
                assetFileNames: (asset) =>
                    asset.names?.some(n => n.endsWith(".css")) ? "app.css" : "assets/[name][extname]"
            }
        }
    },
})
