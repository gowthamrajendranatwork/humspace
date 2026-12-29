import { AxeBuilder } from "@axe-core/playwright"
import { expect, test as base, type BrowserContextOptions, type Page } from "@playwright/test"

type Open = (options?: BrowserContextOptions) => Promise<Page>

/** Each page is another device: its own cookies. Fails when any of them reports a problem, such as a blocked file. */
const test = base.extend<{ device: Open }>({
  device: async ({ browser, contextOptions }, provide) => {
    const problems: string[] = []
    await provide(async (options) => {
      const context = await browser.newContext({ ...contextOptions, ...options })
      const page = await context.newPage()
      page.on("pageerror", (error) => problems.push(error.message))
      page.on("console", (message) => {
        // The test itself switches the network off once.
        if (message.type() === "error" && !message.text().includes("ERR_INTERNET_DISCONNECTED")) {
          problems.push(message.text())
        }
      })
      return page
    })
    await Promise.all(browser.contexts().map((context) => context.close()))
    expect(problems).toEqual([])
  },
})

async function expectAccessible(page: Page) {
  // Colors are measured after animations end.
  await page.evaluate(() => Promise.all(document.getAnimations().map((animation) => animation.finished.catch(() => undefined))))
  const { violations } = await new AxeBuilder({ page }).analyze()
  expect(violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(" ")).join(", ")}`)).toEqual([])
  const tooWide = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)
  expect(tooWide, "the page scrolls sideways").toBeLessThanOrEqual(0)
}

for (const colorScheme of ["light", "dark"] as const) {
  test(`a party gathers: invite, open a room, join two teams, see it on the TV (${colorScheme})`, async ({ device }, info) => {
    const run = `${info.project.name}-${colorScheme}-${Date.now()}`

    // The owner makes a code for one new host. Local containers sign you in without a password.
    const owner = await device({ colorScheme })
    await owner.goto("/auth/login?user=dev&returnUrl=/owner")
    await owner.getByLabel("Who is it for?").fill(run)
    await owner.getByRole("button", { name: "Create the code" }).click()
    const testerCode = await owner.getByText(/^[A-Z2-9]{4}-[A-Z2-9]{4}$/).innerText()
    await expect(owner.getByRole("button", { name: `End now: ${run}` })).toBeVisible()
    await expectAccessible(owner)

    const host = await device({ colorScheme })
    await host.goto("/")
    await expectAccessible(host)
    await host.goto("/privacy")
    await expect(host.getByRole("heading", { name: "If you host" })).toBeVisible()
    await expectAccessible(host)
    await host.goto("/")
    await host.getByRole("link", { name: "Host a game" }).click()
    await expect(host.getByRole("heading", { name: "Sign in to host" })).toBeVisible()
    await expectAccessible(host)
    await host.goto(`/auth/login?user=host-${run}&returnUrl=/host`)
    await host.getByLabel("Tester code").fill(testerCode)
    await expectAccessible(host)
    await host.getByRole("button", { name: "Use this code" }).click()
    await host.getByRole("button", { name: "Open a room" }).click()
    await expect(host).toHaveURL(/\/room\/[A-Z]{4}$/)
    const code = host.url().slice(-4)
    await expect(host.getByRole("heading", { name: "Join your own game" })).toBeVisible()
    await expectAccessible(host)

    const tv = await device({ colorScheme, viewport: { width: 1920, height: 1080 }, isMobile: false })
    await tv.goto("/tv")
    await expectAccessible(tv)
    await tv.getByLabel("Room code").fill(code.toLowerCase())
    await tv.getByRole("button", { name: "Go" }).click()
    await expect(tv.getByRole("img", { name: /Code to join/ })).toHaveCount(2)
    await expect(tv.getByRole("button", { name: "Sound is on" })).toBeVisible() // Typing the code allowed it.

    await host.getByLabel("Your name").fill("Ravi")
    await host.getByRole("radio", { name: "Blue" }).check()
    await host.getByRole("button", { name: "Join the Blue team" }).click()
    const asha = await device({ colorScheme })
    await asha.goto(`/join/${code}/red`)
    await expectAccessible(asha)
    await asha.getByLabel("Your name").fill("Asha")
    await asha.getByRole("button", { name: "Join the Red team" }).click()
    await expect(tv.getByRole("listitem")).toHaveText(["Asha", "Ravi"])
    await expectAccessible(tv)
    await expectAccessible(host)
    await expectAccessible(asha)

    // The other team's code.
    await asha.goto(`/join/${code}/blue`)
    await expect(asha.getByRole("heading", { name: "Asha, move to Blue?" })).toBeVisible()
    await expectAccessible(asha)
    await asha.getByRole("button", { name: "Move to Blue" }).click()
    await expect(tv.getByRole("listitem")).toHaveText(["Ravi", "Asha"])
    await expect(tv.getByText("Waiting for the first player")).toHaveCount(1)

    // The network drops for a moment. The TV keeps the teams.
    await tv.context().setOffline(true)
    await expect(tv.getByText("Reconnecting…")).toBeVisible()
    await expect(tv.getByRole("listitem")).toHaveCount(2)
    await tv.context().setOffline(false)
    await expect(tv.getByText("Reconnecting…")).toBeHidden()

    await host.getByRole("button", { name: "Remove Asha" }).click()
    await expectAccessible(host)
    await host.getByRole("button", { name: "Remove", exact: true }).click()
    await expect(asha.getByRole("heading", { name: "Join the game" })).toBeVisible()
    await expect(tv.getByRole("listitem")).toHaveText(["Ravi"])

    await host.reload() // The address of a screen must work on its own.
    await expect(host.getByRole("heading", { name: "Ravi" })).toBeVisible()
    await host.getByRole("button", { name: "Sign out" }).click()
    await expect(host.getByRole("link", { name: "Host a game" })).toBeVisible()
    await host.goto("/host")
    await expect(host).toHaveURL(/sign-in/)
  })
}

/** A host, a TV and one player in each team, ready to start. */
async function gather(device: Open, account: string) {
  const owner = await device()
  await owner.goto("/auth/login?user=dev&returnUrl=/owner")
  const headers = { "X-Requested-With": "web" }
  const made = await owner.request.post("/api/owner/codes", { headers, data: { label: "Game", maxUses: 1, daysValid: 1 } })
  const { code: testerCode } = (await made.json()) as { code: string }
  const host = await device()
  await host.goto(`/auth/login?user=${account}-${Date.now()}&returnUrl=/host`)
  expect((await host.request.post("/api/account/code", { headers, data: { code: testerCode } })).ok()).toBe(true)
  await host.reload()
  await host.getByRole("button", { name: "Open a room" }).click()
  await expect(host).toHaveURL(/\/room\/[A-Z]{4}$/)
  const code = host.url().slice(-4)

  const tv = await device({ viewport: { width: 1280, height: 720 }, isMobile: false })
  await tv.goto(`/tv/${code}`)
  const [asha, ravi] = [await device(), await device()]
  for (const [phone, name, team] of [
    [asha, "Asha", "Red"],
    [ravi, "Ravi", "Blue"],
  ] as const) {
    await phone.goto(`/join/${code}/${team.toLowerCase()}`)
    await phone.getByLabel("Your name").fill(name)
    await phone.getByRole("button", { name: `Join the ${team} team` }).click()
  }
  return { host, tv, asha, ravi }
}

test("a whole game: two rounds, a bonus, an objection, an undo, and play again", async ({ device }, info) => {
  const { host, tv, asha, ravi } = await gather(device, `game-${info.project.name}`)
  await host.getByRole("checkbox", { name: /Rapid fire/ }).uncheck()
  await expect(host.getByText("10 games left today")).toBeVisible()
  await expectAccessible(host)
  await host.getByRole("button", { name: "Start the game" }).click()

  /** One turn up to the moment the acting starts. Nobody but the actor and the referee may see the title. */
  async function act(actor: Page, referee: Page) {
    await actor.getByRole("button", { name: "Show my movie" }).click()
    await expect(actor.getByRole("button", { name: "Start" })).toBeVisible()
    const title = await actor.locator("h2[lang=ta]").innerText()
    await expectAccessible(actor)
    await actor.getByRole("button", { name: "Start" }).click()
    await expect(referee.getByRole("heading", { name: title, exact: true })).toBeVisible()
    await expect(tv.getByText(/what is .* acting/)).toBeVisible()
    await expect(tv.getByText(title, { exact: true })).toHaveCount(0)
    return title
  }

  // Warm-up: no clock, one point each.
  await expect(tv.getByText("Asha acts next for Red")).toBeVisible()
  await act(asha, ravi)
  await expect(tv.getByText(/\d:\d\d/)).toHaveCount(0)
  await ravi.getByRole("button", { name: "Hide English letters" }).click()
  await expectAccessible(ravi)
  await ravi.getByRole("button", { name: "Got it" }).click()
  await expect(tv.getByText("Red got it! 1 point.")).toBeVisible()
  await act(ravi, asha)
  await ravi.getByRole("button", { name: "They got it!" }).click()
  await expect(tv.getByText(/Ravi says Blue got it!/)).toBeVisible()
  await expectAccessible(asha)
  await asha.getByRole("button", { name: "Not yet" }).click()
  await expect(tv.getByText("Blue, what is Ravi acting?")).toBeVisible()
  await asha.getByRole("button", { name: "Got it" }).click()

  // Round 2: the clock runs on the TV, and a fast guess is worth 2.
  await act(asha, ravi)
  await expect(tv.getByText(/1:5\d/)).toBeVisible()
  await expectAccessible(tv)
  await expectAccessible(asha)
  await asha.reload() // A phone that locks or reloads comes back to the same turn.
  await expect(asha.getByRole("button", { name: "They got it!" })).toBeVisible()
  await ravi.getByRole("button", { name: "Got it" }).click()
  await expect(tv.getByText("Red got it! 2 points.")).toBeVisible()

  // It was a mistake. The host takes it back, then marks it after all.
  await host.getByText("Host controls").click()
  await expectAccessible(host)
  await host.getByRole("button", { name: "Undo last result" }).click()
  await expect(tv.getByText("Paused by the host")).toBeVisible()
  await host.getByRole("button", { name: "Mark correct" }).click()
  await expect(tv.getByText(/Marked correct by the host/)).toBeVisible()

  await act(ravi, asha)
  await ravi.getByRole("button", { name: "Give up" }).click()
  await expect(tv.getByText("Red wins!")).toBeVisible()
  await expectAccessible(tv)
  await expect(asha.getByRole("heading", { name: "Red wins!" })).toBeVisible()
  await expect(host.getByText("9 games left today")).toBeVisible()
  await host.getByRole("button", { name: "Play again" }).click()
  await expect(tv.getByText("Ravi acts next for Blue")).toBeVisible() // The other team starts.
})

test("rapid fire with movies that the other team queued", async ({ device }, info) => {
  const { host, tv, asha, ravi } = await gather(device, `rapid-${info.project.name}`)

  // Ravi picks one from the list and types one. Asha's phone never shows them.
  await ravi.getByLabel("Add a movie").fill("endhiran")
  await expectAccessible(ravi)
  await ravi.getByRole("button", { name: /Enthiran, 2010/ }).click()
  await expect(ravi.getByLabel("Add a movie")).toHaveValue("")
  await host.getByRole("radio", { name: "English" }).click()
  await expect(ravi.getByRole("heading", { name: "English movies for Red to act" })).toBeVisible()
  await expectAccessible(host)
  await ravi.getByLabel("Add a movie").fill("toy story 3")
  await ravi.getByRole("button", { name: /Toy Story 3/ }).first().click()
  await host.getByRole("radio", { name: "Tamil" }).click()
  await ravi.getByLabel("Add a movie").fill("Our wedding video")
  await ravi.getByRole("button", { name: /as you typed it/ }).click()
  await expect(ravi.getByRole("list", { name: "Waiting for Red" }).getByRole("listitem")).toHaveCount(2)
  await expectAccessible(ravi)
  await expect(asha.getByText("Our wedding video")).toHaveCount(0)

  await host.getByRole("checkbox", { name: /Warm-up/ }).uncheck()
  await host.getByRole("checkbox", { name: /Beat the clock/ }).uncheck()
  await host.getByRole("button", { name: "Start the game" }).click()
  await asha.getByRole("button", { name: "Show my movie" }).click()
  const title = asha.locator("h2[lang=ta]")
  const first = await title.innerText()
  await asha.getByRole("button", { name: "Start" }).click()
  await ravi.getByRole("button", { name: "Got it" }).click()
  await expect(title).not.toHaveText(first)
  expect([first, await title.innerText()].toSorted()).toEqual(["Our wedding video", "எந்திரன்"])
  await expect(tv.getByText("1 guessed so far")).toBeVisible()
  await expect(asha.getByRole("button", { name: "They got it!" })).toBeEnabled()
  await expectAccessible(asha)
  await expectAccessible(ravi)
  await expectAccessible(tv)

  // Both queued movies are used, so the next one comes from the list.
  await asha.getByRole("button", { name: /2 passes left/ }).click()
  await expect(asha.getByRole("button", { name: /1 pass left/ })).toBeVisible()
  await host.getByText("Host controls").click()
  await host.getByRole("button", { name: "Skip this turn" }).click()
  await expect(tv.getByText(`Red got 1 movie: ${first}.`, { exact: false })).toBeVisible()
  await expectAccessible(tv)
  await host.getByRole("button", { name: "Take back last point" }).click()
  await expect(tv.getByText(/Red got 0 movies/)).toBeVisible()
})
