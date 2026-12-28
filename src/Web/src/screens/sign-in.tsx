import { useQuery } from "@tanstack/react-query"
import { Navigate, useSearchParams } from "react-router"

import { buttonVariants } from "@/components/ui/button"
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { sessionQuery } from "@/lib/api"

export function Component() {
  const session = useQuery(sessionQuery)
  const [params] = useSearchParams()
  const returnUrl = params.get("returnUrl") ?? "/"

  if (session.data?.signedIn) {
    return <Navigate to="/" replace />
  }

  return (
    <main className="grid min-h-dvh place-items-center p-4">
      <title>Sign in · FireStarter</title>
      <Card className="w-full max-w-sm">
        <CardHeader>
          <CardTitle>
            <h1>Sign in to FireStarter</h1>
          </CardTitle>
          <CardDescription>Your notes are private to you.</CardDescription>
        </CardHeader>
        <CardContent className="space-y-4">
          {params.has("failed") && (
            <p role="alert" className="text-destructive">
              You were not signed in. Please try again.
            </p>
          )}
          {/* A normal link, because signing in leaves this page and comes back. */}
          <a href={`/auth/login?returnUrl=${encodeURIComponent(returnUrl)}`} className={buttonVariants({ size: "lg", className: "w-full" })}>
            Sign in
          </a>
        </CardContent>
      </Card>
    </main>
  )
}
