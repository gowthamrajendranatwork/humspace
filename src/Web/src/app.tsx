import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query"
import { Link, Navigate, Outlet, useLocation, useParams, useRouteError, type RouteObject } from "react-router"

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
      // The big screen uses its whole space, so it has no header.
      { path: "/tv", lazy: () => import("@/screens/tv-code") },
      { path: "/tv/:code", lazy: () => import("@/screens/tv") },
      {
        Component: Frame,
        children: [
          { path: "/", lazy: () => import("@/screens/lobby") },
          { path: "/privacy", lazy: () => import("@/screens/privacy") },
          { path: "/sign-in", lazy: () => import("@/screens/sign-in") },
          { path: "/join/:code/:team?", Component: OldCode },
          { path: "/room/:code", lazy: () => import("@/screens/room") },
          {
            Component: SignedIn,
            children: [
              { path: "/host", lazy: () => import("@/screens/host") },
              { path: "/owner", lazy: () => import("@/screens/owner") },
            ],
          },
          { path: "*", Component: NotFound },
        ],
      },
    ],
  },
]

/** The QR codes once named a team. Someone may still scan one from a screen that is open since then. */
function OldCode() {
  return <Navigate to={`/room/${useParams().code}`} replace />
}

/** The frame around every screen on a phone. Only hosts sign in, so most people never see "Sign out". */
function Frame() {
  const session = useQuery(sessionQuery)
  const client = useQueryClient()
  const signOut = useMutation({
    mutationFn: api.signOut,
    // Forget this host's data before the next person signs in.
    onSuccess: () => {
      client.clear()
      window.location.assign("/")
    },
    onError: () => toast.add({ type: "error", title: "You are still signed in. Please try again." }),
  })

  return (
    <>
      <a href="#main" className="sr-only focus:not-sr-only focus:absolute focus:p-3">
        Skip to content
      </a>
      <header className="mx-auto flex h-16 max-w-xl items-center justify-between gap-4 px-4">
        <Link to="/" className="font-display text-2xl font-bold">
          Humspace
        </Link>
        {session.data?.signedIn && (
          <Button variant="ghost" onClick={() => signOut.mutate()} disabled={signOut.isPending}>
            Sign out
          </Button>
        )}
      </header>
      <main id="main" tabIndex={-1} className="mx-auto max-w-xl px-4 pt-2 pb-12 outline-none">
        <Outlet />
      </main>
    </>
  )
}

function SignedIn() {
  const session = useQuery(sessionQuery)
  const location = useLocation()

  if (session.isPending) {
    return <Loading />
  }
  if (session.isError) {
    return <Unavailable onRetry={() => void session.refetch()} />
  }
  if (!session.data.signedIn) {
    return <Navigate to={`/sign-in?returnUrl=${encodeURIComponent(location.pathname + location.search)}`} replace />
  }
  return <Outlet />
}

function Loading() {
  return (
    <div role="status" aria-label="Loading" className="mx-auto max-w-xl space-y-4 px-4 py-8">
      <Skeleton className="h-8 w-40" />
      <Skeleton className="h-24" />
      <Skeleton className="h-24" />
    </div>
  )
}

function Unavailable({ onRetry }: { onRetry: () => void }) {
  return (
    <Message title="We can't reach the server">
      <p>Check your connection, then try again.</p>
      <Button onClick={onRetry}>Try again</Button>
    </Message>
  )
}

function NotFound() {
  return (
    <Message title="This page does not exist">
      <Link to="/" className={buttonVariants()}>
        Go to the first page
      </Link>
    </Message>
  )
}

/** Shown when a screen crashes, so the user never sees an empty page. */
function Broken() {
  console.error(useRouteError())
  return <Unavailable onRetry={() => window.location.reload()} />
}
