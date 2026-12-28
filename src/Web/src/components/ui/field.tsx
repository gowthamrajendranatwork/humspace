import { Field as FieldPrimitive } from "@base-ui/react/field"

import { cn } from "@/lib/utils"

/** Connects a label and an error to the control inside it, so that screen readers announce both. */
function Field({ className, ...props }: FieldPrimitive.Root.Props) {
  return <FieldPrimitive.Root data-slot="field" className={cn("flex w-full flex-col gap-2", className)} {...props} />
}

function FieldLabel({ className, ...props }: FieldPrimitive.Label.Props) {
  return <FieldPrimitive.Label data-slot="field-label" className={cn("w-fit text-sm leading-none font-medium", className)} {...props} />
}

/** For controls that are not from Base UI, such as a text area: <FieldControl render={<Textarea />} /> */
function FieldControl(props: FieldPrimitive.Control.Props) {
  return <FieldPrimitive.Control {...props} />
}

function FieldError({ className, ...props }: FieldPrimitive.Error.Props) {
  return <FieldPrimitive.Error data-slot="field-error" className={cn("text-sm text-destructive", className)} {...props} />
}

export { Field, FieldControl, FieldError, FieldLabel }
