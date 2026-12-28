# 3. Rooms, players and Google sign-in

**Decided:** hosts sign in with Google. Players and the TV never sign in: a protected cookie recognises their device. A room lives in PostgreSQL, and every screen asks for changes once a second.

- **Google directly, not Entra External ID.** Family and friends already have a Google account, and it is one more OpenID Connect provider for the code we had. It adds one secret to look after. External ID fits when hosts need other ways to sign in.
- **A device cookie for players.** Joining takes a scan and a name. Joining again from the same phone moves the player instead of adding a second one, so a retry or a scan of the wrong code does no harm. Someone who clears their cookies comes back as a new player.
- **The database row is the lock.** Changes to one room take turns on its row, so the rules hold with any number of API copies. Two rooms never wait for each other.
- **A version number per room.** A screen asks "anything newer than version 41?" and usually gets an empty answer. A phone that slept for ten minutes asks the same question and is up to date.
- **Asking every second, not a live connection.** It needs no extra service and no reconnect logic. 100 rooms of 16 screens are 1,600 small requests a second, which is more than the smallest database should carry, so live updates must come before that.
- **Limits per person, not per address.** A whole party shares one internet address. Each account or device has its own limit, and one address has a much higher one.
- **Room codes have four letters, and guessing is limited.** An address that tries 30 wrong codes in 5 minutes must wait. People already in a room do not notice.
- **Tester codes are stored as a fingerprint.** They are random and long enough that the fingerprint cannot be reversed, so a leaked database gives nobody a working code.

**What would change our minds:** more than about 10 rooms at once. Then SignalR sends "version 42 is out", and the screens ask only when they hear it.
