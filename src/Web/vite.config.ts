import tailwindcss from "@tailwindcss/vite"
import react from "@vitejs/plugin-react"
import { defineConfig } from "vitest/config"

const api = "http://localhost:8080"

export default defineConfig({
  plugins: [react(), tailwindcss()],
  // Relative addresses, so that the API can point the page at the files of its own version. See Platform/Web.cs.
  base: "./",
  resolve: { alias: { "@": new URL("./src", import.meta.url).pathname } },
  // While developing, the page and the API share one address, as they do in production.
  server: { proxy: { "/api": api, "/auth": api } },
  test: {
    environment: "jsdom",
    include: ["src/**/*.test.tsx"],
    setupFiles: "src/test/setup.ts",
    coverage: {
      include: ["src/**/*.{ts,tsx}"],
      exclude: ["src/components/ui/**", "src/main.tsx", "src/test/**"],
      thresholds: { lines: 80 },
    },
  },
})
