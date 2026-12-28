import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query"
import { Link, useNavigate, useParams } from "react-router"

import { Message } from "@/components/message"
import { Button, buttonVariants } from "@/components/ui/button"
import {
  Dialog,
  DialogClose,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
  DialogTrigger,
} from "@/components/ui/dialog"
import { Skeleton } from "@/components/ui/skeleton"
import { toast } from "@/components/ui/toast"
import { analysisQuery, api, ApiError, noteQuery, notesQuery } from "@/lib/api"

const day = new Intl.DateTimeFormat(undefined, { dateStyle: "long" })

export function Component() {
  const { id = "" } = useParams()
  const note = useQuery(noteQuery(id))
  const analysis = useQuery({ ...analysisQuery(id), enabled: note.isSuccess })

  if (note.isPending) {
    return <Skeleton role="status" aria-label="Loading note" className="h-40" />
  }
  if (note.isError) {
    const missing = note.error instanceof ApiError && note.error.status === 404
    return (
      <Message title={missing ? "This note does not exist" : "This note could not be loaded"}>
        <Link to="/" className={buttonVariants()}>
          Go to your notes
        </Link>
      </Message>
    )
  }

  return (
    <article className="space-y-6">
      <title>{`${note.data.title} · FireStarter`}</title>
      <Link to="/" className="inline-block text-sm text-muted-foreground underline underline-offset-4 hover:text-foreground">
        All notes
      </Link>
      <header className="flex items-start justify-between gap-4">
        <div className="min-w-0 space-y-1">
          <h1 className="text-2xl font-semibold tracking-tight wrap-break-word">{note.data.title}</h1>
          <p className="text-sm text-muted-foreground">{day.format(new Date(note.data.createdAt))}</p>
        </div>
        <DeleteNote id={id} />
      </header>
      <p className="whitespace-pre-wrap wrap-break-word">{note.data.body}</p>
      <section aria-labelledby="analysis" className="space-y-2 border-t pt-6 text-sm">
        <h2 id="analysis" className="font-medium">
          Analysis
        </h2>
        {analysis.isPending && <Skeleton role="status" aria-label="Loading analysis" className="h-5 w-64" />}
        {/* The note still works when the Python service does not. */}
        {analysis.isError && <p className="text-muted-foreground">The analysis is not available right now.</p>}
        {analysis.data && (
          <p className="text-muted-foreground">
            {analysis.data.words} words, {analysis.data.sentences} sentences. Most used: {analysis.data.top_terms.join(", ")}
          </p>
        )}
      </section>
    </article>
  )
}

function DeleteNote({ id }: { id: string }) {
  const client = useQueryClient()
  const navigate = useNavigate()
  const remove = useMutation({
    mutationFn: () => api.deleteNote(id),
    onSuccess: async () => {
      await navigate("/")
      client.removeQueries({ queryKey: noteQuery(id).queryKey, type: "inactive" })
      await client.invalidateQueries({ queryKey: notesQuery.queryKey, exact: true })
      toast.add({ type: "success", title: "Note deleted" })
    },
    onError: () => toast.add({ type: "error", title: "The note was not deleted. Please try again." }),
  })

  return (
    <Dialog>
      <DialogTrigger render={<Button variant="destructive" />}>Delete</DialogTrigger>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>Delete this note?</DialogTitle>
          <DialogDescription>You cannot get it back.</DialogDescription>
        </DialogHeader>
        <DialogFooter>
          <DialogClose render={<Button variant="outline" />}>Cancel</DialogClose>
          <Button variant="destructive" onClick={() => remove.mutate()} disabled={remove.isPending}>
            Delete note
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  )
}
