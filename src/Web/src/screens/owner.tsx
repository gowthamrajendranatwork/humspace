import { Form } from "@base-ui/react/form"
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query"

import { Message } from "@/components/message"
import { ShareCode } from "@/components/share-code"
import { Button } from "@/components/ui/button"
import { Field, FieldError, FieldLabel } from "@/components/ui/field"
import { Input } from "@/components/ui/input"
import { toast } from "@/components/ui/toast"
import { api, codesQuery, hasStatus, hostsQuery, type Code, type Host } from "@/lib/api"

export function Component() {
  const hosts = useQuery(hostsQuery)
  const codes = useQuery(codesQuery)

  if (hasStatus(hosts.error, 403)) {
    return <Message title="This page is for the owner of the site" />
  }

  return (
    <div className="space-y-10">
      <title>Hosts and tester codes · Humspace</title>
      <h1 className="text-3xl font-bold">Hosts and tester codes</h1>
      {(hosts.isError || codes.isError) && (
        <div role="alert" className="space-y-3">
          <p>Not everything could be loaded.</p>
          <Button onClick={() => void Promise.all([hosts.refetch(), codes.refetch()])}>Try again</Button>
        </div>
      )}
      <CreateCode />
      <section className="space-y-3">
        <h2 className="text-xl font-semibold">Tester codes</h2>
        <ul className="divide-y rounded-2xl border bg-card">
          {codes.data?.length === 0 && <li className="p-4 text-muted-foreground">No codes yet</li>}
          {codes.data?.map((code) => <CodeRow key={code.id} code={code} />)}
        </ul>
      </section>
      <section className="space-y-3">
        <h2 className="text-xl font-semibold">Everyone who signed in</h2>
        <ul className="divide-y rounded-2xl border bg-card">
          {hosts.data?.length === 0 && <li className="p-4 text-muted-foreground">Nobody yet</li>}
          {hosts.data?.map((host) => <HostRow key={host.id} host={host} />)}
        </ul>
      </section>
    </div>
  )
}

function CreateCode() {
  const client = useQueryClient()
  const create = useMutation({
    mutationFn: api.createCode,
    onSuccess: () => client.invalidateQueries({ queryKey: codesQuery.queryKey }),
  })

  return (
    <section className="space-y-4">
      <h2 className="text-xl font-semibold">New tester code</h2>
      <Form<{ label: string; maxUses: string; daysValid: string }>
        className="space-y-4"
        onFormSubmit={({ label, maxUses, daysValid }) => create.mutate({ label, maxUses: Number(maxUses), daysValid: Number(daysValid) })}
      >
        <Field name="label">
          <FieldLabel>Who is it for?</FieldLabel>
          <Input required maxLength={60} pattern=".*\S.*" />
          <FieldError>Write a few words, so you know this code later.</FieldError>
        </Field>
        <div className="grid grid-cols-2 gap-3">
          <Field name="maxUses">
            <FieldLabel>How many people</FieldLabel>
            <Input type="number" required min={1} max={500} defaultValue={1} />
            <FieldError>From 1 to 500.</FieldError>
          </Field>
          <Field name="daysValid">
            <FieldLabel>Works for (days)</FieldLabel>
            <Input type="number" required min={1} max={365} defaultValue={7} />
            <FieldError>From 1 to 365.</FieldError>
          </Field>
        </div>
        {create.isError && (
          <p role="alert" className="text-destructive">
            The code was not created. Please try again.
          </p>
        )}
        <Button type="submit" size="lg" className="w-full" disabled={create.isPending}>
          Create the code
        </Button>
      </Form>
      {create.data && <ShareCode code={create.data.code} />}
    </section>
  )
}

function CodeRow({ code }: { code: Code }) {
  const client = useQueryClient()
  const end = useMutation({
    mutationFn: () => api.endCode(code.id),
    onSuccess: () => client.invalidateQueries({ queryKey: codesQuery.queryKey }),
    onError: () => toast.add({ type: "error", title: "The code still works. Please try again." }),
  })

  return (
    <li className="flex min-h-16 items-center justify-between gap-3 px-4 py-2">
      <div className="min-w-0">
        <p className="font-medium break-words">{code.label}</p>
        <p className="text-sm text-muted-foreground">
          {code.uses} of {code.maxUses} used, {code.works ? `works until ${new Date(code.expiresAt).toLocaleDateString()}` : "no longer works"}
        </p>
      </div>
      {code.works && (
        <Button variant="outline" aria-label={`End now: ${code.label}`} onClick={() => end.mutate()} disabled={end.isPending}>
          End now
        </Button>
      )}
    </li>
  )
}

function HostRow({ host }: { host: Host }) {
  const client = useQueryClient()
  const change = useMutation({
    mutationFn: api.changeHost,
    onSuccess: () => client.invalidateQueries({ queryKey: hostsQuery.queryKey }),
    onError: () => toast.add({ type: "error", title: "Nothing was changed. Please try again." }),
  })
  const mayHost = host.kind === "tester" && !host.disabled

  return (
    <li className="flex min-h-16 items-center justify-between gap-3 px-4 py-2">
      <div className="min-w-0">
        <p className="font-medium break-words">{host.name}</p>
        <p className="text-sm break-all text-muted-foreground">{host.email}</p>
        <p className="text-sm">{host.disabled ? "Switched off" : host.kind === "tester" ? "Tester" : "Can't host yet"}</p>
      </div>
      <Button
        variant="outline"
        aria-label={mayHost ? `Switch off: ${host.name}` : `Let them host: ${host.name}`}
        disabled={change.isPending}
        onClick={() => change.mutate({ ...host, kind: "tester", disabled: mayHost })}
      >
        {mayHost ? "Switch off" : "Let them host"}
      </Button>
    </li>
  )
}
