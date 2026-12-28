import { Form } from "@base-ui/react/form"
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query"
import { Link, useNavigate } from "react-router"

import { Button, buttonVariants } from "@/components/ui/button"
import { Field, FieldError, FieldLabel } from "@/components/ui/field"
import { Input } from "@/components/ui/input"
import { Skeleton } from "@/components/ui/skeleton"
import { accountQuery, api, hasStatus, openRoomsQuery } from "@/lib/api"
import { cn } from "@/lib/utils"

export function Component() {
  const account = useQuery(accountQuery)

  return (
    <div className="space-y-8">
      <title>Host a game · Humspace</title>
      <h1 className="text-3xl font-bold">Host a game</h1>
      {account.isPending && <Skeleton className="h-24" />}
      {account.isError && (
        <div role="alert" className="space-y-3">
          <p>Your account could not be loaded.</p>
          <Button onClick={() => void account.refetch()}>Try again</Button>
        </div>
      )}
      {account.data && (account.data.canHost ? <Rooms /> : <Invitation name={account.data.name} />)}
      {account.data?.isOwner && (
        <Link to="/owner" className={cn(buttonVariants({ variant: "outline", size: "lg" }))}>
          Hosts and tester codes
        </Link>
      )}
    </div>
  )
}

function Rooms() {
  const rooms = useQuery(openRoomsQuery)
  const navigate = useNavigate()
  const client = useQueryClient()
  const open = useMutation({
    mutationFn: api.openRoom,
    onSuccess: async (room) => {
      await navigate(`/room/${room.code}`)
    },
    onSettled: () => client.invalidateQueries({ queryKey: openRoomsQuery.queryKey }),
  })

  return (
    <>
      <div className="space-y-3">
        <p className="text-muted-foreground">A room is your party. Everyone joins it once, and it stays open for 12 hours.</p>
        <Button size="lg" className="w-full" onClick={() => open.mutate()} disabled={open.isPending}>
          {open.isPending ? "Opening…" : "Open a room"}
        </Button>
        {open.isError && (
          <p role="alert" className="text-destructive">
            {hasStatus(open.error, 409) ? "You already have three rooms open. Close one of them first." : "The room did not open. Please try again."}
          </p>
        )}
      </div>
      {rooms.data && rooms.data.length > 0 && (
        <section className="space-y-3">
          <h2 className="text-xl font-semibold">Your open rooms</h2>
          <ul className="space-y-2">
            {rooms.data.map((room) => (
              <li key={room.code}>
                <Link
                  to={`/room/${room.code}`}
                  className="flex h-16 items-center justify-between rounded-xl border bg-card px-5 outline-none hover:bg-muted focus-visible:ring-3 focus-visible:ring-ring"
                >
                  <span className="font-display text-2xl font-bold tracking-[0.2em]">{room.code}</span>
                  <span className="text-sm text-muted-foreground">
                    until {new Date(room.closesAt).toLocaleTimeString([], { hour: "numeric", minute: "2-digit" })}
                  </span>
                </Link>
              </li>
            ))}
          </ul>
        </section>
      )}
    </>
  )
}

function Invitation({ name }: { name: string }) {
  const client = useQueryClient()
  const redeem = useMutation({
    mutationFn: ({ code }: { code: string }) => api.redeemCode(code),
    onSuccess: (account) => client.setQueryData(accountQuery.queryKey, account),
  })

  return (
    <div className="space-y-5">
      <p>
        Hi {name}. Hosting is by invitation for now. If someone gave you a tester code, type it here. To play in someone else's game you need no
        code, only their room.
      </p>
      <Form<{ code: string }> className="space-y-4" onFormSubmit={(input) => redeem.mutate(input)}>
        <Field name="code">
          <FieldLabel>Tester code</FieldLabel>
          <Input required maxLength={40} autoComplete="off" autoCapitalize="characters" spellCheck={false} />
          <FieldError>Type the code you were given.</FieldError>
        </Field>
        {redeem.isError && (
          <p role="alert" className="text-destructive">
            {hasStatus(redeem.error, 404)
              ? "This code does not work. It may be mistyped, used up or expired."
              : hasStatus(redeem.error, 429)
                ? "Too many wrong codes. Wait five minutes and try again."
                : "That did not work. Please try again."}
          </p>
        )}
        <Button type="submit" size="lg" className="w-full" disabled={redeem.isPending}>
          Use this code
        </Button>
      </Form>
    </div>
  )
}
