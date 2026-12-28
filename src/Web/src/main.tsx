import { QueryClientProvider } from "@tanstack/react-query"
import { StrictMode } from "react"
import { createRoot } from "react-dom/client"
import { createBrowserRouter, RouterProvider } from "react-router"

import { routes } from "@/app"
import { Toaster } from "@/components/ui/toast"
import { createQueryClient } from "@/lib/api"
import "@/index.css"

// A tab left open during a release asks for screens of a version that is gone. Reload once to get the new one.
window.addEventListener("vite:preloadError", (event) => {
  const last = Number(sessionStorage.getItem("reloaded") ?? 0)
  if (Date.now() - last > 60_000) {
    event.preventDefault()
    sessionStorage.setItem("reloaded", String(Date.now()))
    window.location.reload()
  }
})

createRoot(document.getElementById("root")!).render(
  <StrictMode>
    <QueryClientProvider client={createQueryClient()}>
      <Toaster>
        <RouterProvider router={createBrowserRouter(routes)} />
      </Toaster>
    </QueryClientProvider>
  </StrictMode>,
)
