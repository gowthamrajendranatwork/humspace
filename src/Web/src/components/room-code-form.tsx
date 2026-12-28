import { Form } from "@base-ui/react/form"
import { useNavigate } from "react-router"

import { Button } from "@/components/ui/button"
import { Field, FieldError, FieldLabel } from "@/components/ui/field"
import { Input } from "@/components/ui/input"

/** Asks for the four letters of a room, then opens `to` followed by the code. */
export function RoomCodeForm({ to, label }: { to: string; label: string }) {
  const navigate = useNavigate()
  return (
    <Form<{ code: string }> className="flex items-end gap-2" onFormSubmit={({ code }) => void navigate(`${to}${code.trim().toUpperCase()}`)}>
      <Field name="code">
        <FieldLabel>{label}</FieldLabel>
        <Input
          required
          pattern="\s*[A-Za-z]{4}\s*"
          autoCapitalize="characters"
          autoComplete="off"
          autoCorrect="off"
          spellCheck={false}
          className="font-display text-xl font-bold tracking-[0.3em] uppercase"
        />
        <FieldError>A room code has four letters.</FieldError>
      </Field>
      <Button type="submit" size="lg" variant="outline" className="self-start mt-[1.375rem]">
        Go
      </Button>
    </Form>
  )
}
