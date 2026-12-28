import { Form } from "@base-ui/react/form"
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query"
import { useState } from "react"
import { Link } from "react-router"

import { Button } from "@/components/ui/button"
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card"
import { Dialog, DialogClose, DialogContent, DialogFooter, DialogHeader, DialogTitle, DialogTrigger } from "@/components/ui/dialog"
import { Field, FieldControl, FieldError, FieldLabel } from "@/components/ui/field"
import { Input } from "@/components/ui/input"
import { Skeleton } from "@/components/ui/skeleton"
import { Textarea } from "@/components/ui/textarea"
import { toast } from "@/components/ui/toast"
import { api, notesQuery, type NewNote as NoteInput } from "@/lib/api"

export function Component() {
  const notes = useQuery(notesQuery)

  return (
    <div className="space-y-6">
      <title>Notes · FireStarter</title>
      <div className="flex items-center justify-between">
        <h1 className="text-2xl font-semibold tracking-tight">Notes</h1>
        <NewNote />
      </div>

      {notes.isPending && (
        <div role="status" aria-label="Loading notes" className="space-y-3">
          <Skeleton className="h-20" />
          <Skeleton className="h-20" />
        </div>
      )}
      {notes.isError && (
        <div role="alert" className="flex items-center gap-4 text-sm">
          Your notes could not be loaded.
          <Button variant="outline" onClick={() => void notes.refetch()}>
            Try again
          </Button>
        </div>
      )}
      {notes.data?.length === 0 && (
        <p className="rounded-xl border border-dashed p-10 text-center text-sm text-muted-foreground">
          No notes yet. Write your first one.
        </p>
      )}
      {notes.data && notes.data.length > 0 && (
        <ul className="space-y-3">
          {notes.data.map((note) => (
            <li key={note.id}>
              <Card size="sm" className="relative transition-colors focus-within:ring-ring hover:bg-muted/50">
                <CardHeader>
                  <CardTitle>
                    <h2>
                      <Link to={`/notes/${note.id}`} className="outline-none after:absolute after:inset-0">
                        {note.title}
                      </Link>
                    </h2>
                  </CardTitle>
                </CardHeader>
                <CardContent className="line-clamp-2 text-muted-foreground">{note.body}</CardContent>
              </Card>
            </li>
          ))}
        </ul>
      )}
    </div>
  )
}

function NewNote() {
  const [open, setOpen] = useState(false)
  const client = useQueryClient()
  const create = useMutation({
    mutationFn: api.createNote,
    onSuccess: async () => {
      await client.invalidateQueries({ queryKey: notesQuery.queryKey, exact: true })
      setOpen(false)
      toast.add({ type: "success", title: "Note saved" })
    },
  })

  return (
    <Dialog
      open={open}
      onOpenChange={(next) => {
        setOpen(next)
        create.reset()
      }}
    >
      <DialogTrigger render={<Button />}>New note</DialogTrigger>
      <DialogContent>
        <Form<NoteInput> className="contents" onFormSubmit={(input) => create.mutate(input)}>
          <DialogHeader>
            <DialogTitle>New note</DialogTitle>
          </DialogHeader>
          {/* The same limits as the API, which checks them again. */}
          <Field name="title">
            <FieldLabel>Title</FieldLabel>
            <Input required maxLength={200} />
            <FieldError match="valueMissing">Give the note a title.</FieldError>
          </Field>
          <Field name="body">
            <FieldLabel>Text</FieldLabel>
            <FieldControl render={<Textarea required maxLength={20_000} rows={5} />} />
            <FieldError match="valueMissing">Write some text.</FieldError>
          </Field>
          {create.isError && (
            <p role="alert" className="text-destructive">
              The note was not saved. Please try again.
            </p>
          )}
          <DialogFooter>
            <DialogClose render={<Button variant="outline" />}>Cancel</DialogClose>
            <Button type="submit" disabled={create.isPending}>
              {create.isPending ? "Saving…" : "Save"}
            </Button>
          </DialogFooter>
        </Form>
      </DialogContent>
    </Dialog>
  )
}
