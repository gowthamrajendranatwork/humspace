import { useQuery } from "@tanstack/react-query"
import { Link, Navigate, useSearchParams } from "react-router"

import { buttonVariants } from "@/components/ui/button"
import { sessionQuery } from "@/lib/api"

export function Component() {
  const session = useQuery(sessionQuery)
  const [params] = useSearchParams()
  const returnUrl = params.get("returnUrl") ?? "/host"

  if (session.data?.signedIn) {
    return <Navigate to="/host" replace />
  }

  return (
    <div className="space-y-6 py-8">
      <title>Sign in · Humspace</title>
      <div className="space-y-2">
        <h1 className="text-3xl font-bold">Sign in to host</h1>
        <p className="text-muted-foreground">Only the host signs in. Everyone else scans a code and plays.</p>
      </div>
      {params.has("failed") && (
        <p role="alert" className="text-destructive">
          You were not signed in. Please try again.
        </p>
      )}
      {/* A normal link, because signing in leaves this page and comes back. */}
      <a href={`/auth/login?returnUrl=${encodeURIComponent(returnUrl)}`} className={buttonVariants({ size: "lg", className: "w-full" })}>
        Sign in
      </a>
      <p className="text-sm text-muted-foreground">
        We keep your name and email address, and nothing else from your account.{" "}
        <Link to="/privacy" className="underline underline-offset-4">
          Privacy
        </Link>
      </p>
    </div>
  )
}
