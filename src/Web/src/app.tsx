import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query"
import { Link, Navigate, Outlet, useLocation, useRouteError, type RouteObject } from "react-router"

import { Message } from "@/components/message"
import { Button, buttonVariants } from "@/components/ui/button"
import { Skeleton } from "@/components/ui/skeleton"
import { toast } from "@/components/ui/toast"
import { api, sessionQuery } from "@/lib/api"

/** Each screen's code loads only when someone opens it. */
export const routes: RouteObject[] = [
  {
    ErrorBoundary: Broken,
    HydrateFallback: Loading,
    children: [
      { path: "/sign-in", lazy: () => import("@/screens/sign-in") },
      {
        Component: SignedIn,
        children: [
          { path: "/", lazy: () => import("@/screens/notes") },
          { path: "/notes/:id", lazy: () => import("@/screens/note") },
          { path: "*", Component: NotFound },
        ],
      },
    ],
  },
]

/** The frame around every screen that needs a signed-in user. */
function SignedIn() {
  const session = useQuery(sessionQuery)
  const location = useLocation()
  const client = useQueryClient()
  const signOut = useMutation({
    mutationFn: api.signOut,
    // Forget this user's data before the next person signs in.
    onSuccess: () => {
      client.clear()
      window.location.assign("/sign-in")
    },
    onError: () => toast.add({ type: "error", title: "You are still signed in. Please try again." }),
  })

  if (session.isPending) {
    return <Loading />
  }
  if (session.isError) {
    return <Unavailable onRetry={() => void session.refetch()} />
  }
  if (!session.data.signedIn) {
    return <Navigate to={`/sign-in?returnUrl=${encodeURIComponent(location.pathname + location.search)}`} replace />
  }

  return (
    <>
      <a href="#main" className="sr-only focus:not-sr-only focus:absolute focus:p-3">
        Skip to content
      </a>
      <header className="border-b">
        <div className="mx-auto flex h-14 max-w-3xl items-center justify-between gap-4 px-4">
          <Link to="/" className="font-semibold">
            FireStarter
          </Link>
          <div className="flex min-w-0 items-center gap-3 text-sm">
            <span className="truncate text-muted-foreground">{session.data.name}</span>
            <Button variant="outline" onClick={() => signOut.mutate()} disabled={signOut.isPending}>
              Sign out
            </Button>
          </div>
        </div>
      </header>
      <main id="main" tabIndex={-1} className="mx-auto max-w-3xl px-4 py-8 outline-none">
        <Outlet />
      </main>
    </>
  )
}

function Loading() {
  return (
    <div role="status" aria-label="Loading" className="mx-auto max-w-3xl space-y-4 px-4 py-8">
      <Skeleton className="h-8 w-40" />
      <Skeleton className="h-24" />
      <Skeleton className="h-24" />
    </div>
  )
}

function Unavailable({ onRetry }: { onRetry: () => void }) {
  return (
    <main>
      <Message title="We can't reach the server">
        <p>Check your connection, then try again.</p>
        <Button onClick={onRetry}>Try again</Button>
      </Message>
    </main>
  )
}

function NotFound() {
  return (
    <Message title="This page does not exist">
      <Link to="/" className={buttonVariants()}>
        Go to your notes
      </Link>
    </Message>
  )
}

/** Shown when a screen crashes, so the user never sees an empty page. */
function Broken() {
  console.error(useRouteError())
  return <Unavailable onRetry={() => window.location.reload()} />
}
