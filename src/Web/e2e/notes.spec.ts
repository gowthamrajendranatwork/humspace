import { AxeBuilder } from "@axe-core/playwright"
import { expect, test as base, type Page } from "@playwright/test"

/** Fails when the browser reports any problem, such as a file blocked by the security policy. */
const test = base.extend<{ problems: string[] }>({
  problems: [
    async ({ page }, use) => {
      const problems: string[] = []
      page.on("pageerror", (error) => problems.push(error.message))
      page.on("console", (message) => {
        if (message.type() === "error") {
          problems.push(message.text())
        }
      })
      await use(problems)
      expect(problems).toEqual([])
    },
    { auto: true },
  ],
})

async function expectAccessible(page: Page) {
  // Colors are measured after animations end.
  await page.evaluate(() => Promise.all(document.getAnimations().map((animation) => animation.finished.catch(() => undefined))))
  const { violations } = await new AxeBuilder({ page }).analyze()
  expect(violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(" ")).join(", ")}`)).toEqual([])
}

for (const colorScheme of ["light", "dark"] as const) {
  test(`sign in, write a note, read its analysis and delete it (${colorScheme})`, async ({ page }, info) => {
    await page.emulateMedia({ colorScheme })
    await page.goto("/")
    await expect(page.getByRole("heading", { name: "Sign in to FireStarter" })).toBeVisible()
    await expectAccessible(page)

    // Local containers sign you in without a password. Each run gets its own user.
    await page.goto(`/auth/login?user=browser-${info.project.name}-${colorScheme}-${Date.now()}`)
    await expect(page.getByText("No notes yet")).toBeVisible()

    await page.getByRole("button", { name: "New note" }).click()
    await page.getByRole("button", { name: "Save" }).click()
    await expect(page.getByText("Give the note a title.")).toBeVisible()
    await expectAccessible(page)
    await page.getByLabel("Title").fill("From a browser")
    await page.getByLabel("Text").fill("One fish. Two fish.")
    await page.getByRole("button", { name: "Save" }).click()
    await expect(page.getByRole("link", { name: "From a browser" })).toBeVisible()
    await expectAccessible(page)

    await page.getByRole("link", { name: "From a browser" }).click()
    await expect(page.getByText("4 words, 2 sentences")).toBeVisible()
    await page.reload() // The address of a screen must work on its own.
    await expect(page.getByText("4 words, 2 sentences")).toBeVisible()
    await expectAccessible(page)

    await page.getByRole("button", { name: "Delete" }).click()
    await expectAccessible(page)
    await page.getByRole("button", { name: "Delete note" }).click()
    await expect(page.getByText("No notes yet")).toBeVisible()

    await page.getByRole("button", { name: "Sign out" }).click()
    await expect(page.getByRole("heading", { name: "Sign in to FireStarter" })).toBeVisible()
    await page.goto("/")
    await expect(page).toHaveURL(/sign-in/)
  })
}
