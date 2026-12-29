# What's new in Capsule

Each version's notes, newest first. The [Releases page](https://github.com/vorgtrom/capsule-notch/releases) has the
download for each one. A release takes its notes from its section here.

## Unreleased

- The Claude ring stops spinning when Claude reports that a prompt hit a rate limit or never started a turn, even if the stop hook is missing.
- Weekly limits with different reset times now appear separately. Each keeps its own usage history.
- A turn that goes quiet for more than 30 minutes can still notify you when it finishes.
- Clipboard previews keep emoji intact at the end of a shortened line.

## v1.18.0

- **A quote of the day.** The foot of the panel shows one line a day, with who wrote it and the book it's from. There are
  56, all from books in the public domain and checked against them. They ship inside Capsule, so nothing is
  downloaded. Turn off **Quote of the day** in Settings to hide it.
- **Themes.** Settings opens with six looks to pick from: Capsule (as it has always been), Midnight, Forest, Plum, Sand and
  High contrast. Each has a dark and a light side and follows Windows between them. Green, yellow, red and amber mean
  the same in every theme.
- **Tiles from other people.** Anyone can make a tile as a small JSON file. Put it in the tiles folder, switch it on under
  **Settings → Connections → Tiles**, and it shows on a Tiles tab. A tile file only says what to show. It can't run
  anything, connect anywhere or reach your sign-ins. **Add a sample** gives you one to start from.
- **Use it before it resets.** Turn on **Remind me of an unused weekly limit** in Settings, and Capsule tells you once
  when a weekly limit resets within a day and less than half of it is used. Click it for your saved ideas.
- **A slimmer scroll bar.** Settings and every other page that scrolls have a thin, rounded scroll bar in place of Windows'
  wide white one, and the page no longer moves aside for it.
- **Ask Claude about an idea.** Each saved idea has an **Ask** button that puts it in the Ask Claude box, ready for you
  to check and send.
- **The API value counts the newest models.** Claude Opus 5.6 and Sonnet 5.6, and GPT-6.2 and 6.3, had no price in
  Capsule, so their use was left out and the total looked stuck.
- **Lighter in the background.** Capsule reads Claude's logs faster, writes its usage files less often, and no longer
  runs a hidden animation while the capsule is slim.

## v1.17.1

Fixes from a full review. Nothing new to set up.

- **Safer approvals.** A click made before a request appeared can't approve it, even if Capsule was busy. A command that
  asks to run outside Claude's sandbox is now left for you to answer in Claude. The "Risky" hint catches more commands
  and no longer blames the wrong one.
- **Your data is kept.** A settings or usage file that is locked or damaged is tried again and kept as a copy, not
  replaced. Pasting several lines keeps every line. A half-typed event stays when you leave the Calendar tab, and a
  paused focus timer survives a shorter length.
- **Steadier sign-ins.** A Google rate limit no longer shows as "Sign in again", and signing in again no longer cancels
  the sign-in you just made. Signing out of Higgsfield, or signing in to Claude again, takes effect straight away.
- **Less CPU and fewer freezes.** The ring takes about a third less CPU while it spins. Scan QR reads in the background,
  so a busy screen no longer freezes Capsule.
- **Smaller fixes.** One limit no longer alerts twice when its reset time shifts slightly. Long events mark all their
  days in the month, and an event in the hour the clocks skip is saved. GitHub checks say when a repository has moved.
  **Give feedback** on a plan is ready to type in straight away.

## v1.17.0

- **Share your usage as a picture.** The Usage page has a Share button. It makes a card with your total tokens, longest
  streak, active days, favourite model and the last 26 weeks. Copy it, save it as a PNG, or copy a caption with the link.
  The card is made on your PC and nothing is uploaded. It never shows project names, limits or sessions, and API value
  stays off unless you turn it on.
- **The Usage page also gives your total including cached tokens,** the count most other trackers show.
- **The 5-hour limit is always on top of the card,** with the weekly limits under it. The ring still shows whichever limit
  is closest to running out.
- **Sign in with Google in one click.** Capsule now comes with its own Google sign-in: click **Sign in with Google** in
  Settings and allow access, with no Google Cloud setup. The calendar link and your own client stay as other ways.
  Until Google has verified Capsule, its sign-in page warns that the app isn't verified, and only 100 people can use it.

## v1.16.0

- **Everything grows out of the capsule.** The slim capsule is a shorter line that stretches open. The panel grows out of
  the capsule and shrinks back into it. On the left and right edges, a curved neck joins the card to the capsule and
  slides along it from ring to ring.
- **A clearer card.** The limit closest to running out is in large type, and the others take one line each. Finished
  sessions are left out; the panel still lists them.
- **The whole month on the Calendar tab.** It sits under today's and tomorrow's events, with no extra click.
- **A switch for the Higgsfield ring.** Turn it off in Settings and stay signed in.
- **Tidier screens.** Settings and the welcome window group their rows on tiles, the Usage page leads with its total, and
  the Music tile fades in the artwork's own colour.
- **Easier to read.** "Near limit" is now clear in light mode, your chosen answer to a question is outlined, and **Next**
  and **Send** stand out.
- **Fixed:** the blur no longer shows as a faint larger box ahead of a card or the panel as it opens.

## v1.15.0

- **A welcome on first run.** It shows how to use the capsule, and connects Claude Code and Codex, opens Settings or turns
  on starting with Windows, each with one click. **How Capsule works** in the menu brings it back.
- **Pin and search your copies.** With Clipboard history on, pin a copy to keep it on top: **Clear** and newer copies
  leave it alone. A search box looks through everything you've copied. Pins last until Capsule quits.
- **Review the right request.** In Sessions, each agent's oldest request shows **Review**. The others show **Queued**
  until their turn. Clicking an outdated row can no longer open a different request.
- **Cancelled Codex turns** show as cancelled and no longer trigger a completion sound or notification.
- **Clipboard** releases old rows when you clear copies or turn history off. Clear keeps your pins.

## v1.14.0

- **Codex chats in your sessions list.** They sit among your Claude sessions on the panel's Home tab, and on the Codex
  card, each with its project, model and context. With **Notify when long turns finish** on, long Codex turns get the
  same notification Claude's do.
- **Click a session to open it.** Any session in the list opens in the Claude or Codex app. One that's waiting on a
  request Capsule holds still opens the request.
- **A reset alert that says who was cut off.** When Claude's limit resets, the notification names the session it
  stopped, and a click opens that session.
- **Pin a screenshot.** Choose **Pin** in Capture, or in a screenshot's preview, to keep it above other windows. Drag to
  move it, scroll to resize it, Esc to close it.

## v1.13.0

**The capsule**
- **The capsule can sit along the top of the screen.** Drag it to the top edge: the rings line up side by side like a
  notch, and the cards, news and panel open below it. Drag it back to a side any time.
- **Mic and camera light.** An amber ring while any app uses your microphone or camera; hover it to see which.
- **Hide from screen sharing.** A Settings switch keeps the panel, cards and news out of screen shares, recordings
  and screenshots.

**Claude Code**
- **Risky commands are flagged.** An approval for something like `rm -rf`, `git push --force`, `git reset --hard`,
  `sudo` or a script piped from the internet shows a red "Risky" line saying why, and a red rim round the command.
- **A tidier sessions list.** One row per session: a dot for its state, the project, one line of what it needs or did
  last, and its context as a thin bar. Your prompt, the model, tokens and cache moved into the row's hover tip. Click
  a waiting session in the panel to answer it, and finished ones fold into one line.
- **Stopped sessions.** A turn that ends on an API error (a rate limit, an outage, signed out) shows in red with why,
  instead of looking done, and plays the attention sound.

**Your day**
- **Join meetings from the capsule.** Events with a Meet, Zoom, Teams or Webex link get a Join button on the Calendar
  tile, and a pill a minute before they start that joins on a click.
- **Scan QR codes on your screen.** Capture has a **Scan QR** mode (Q): it reads the screen your pointer is on and shows
  what the code holds, with Open for links, Copy password for Wi-Fi, and Copy. No phone needed, and it works offline.
- **Higgsfield credits.** Sign in to Higgsfield under Settings → Connections and the panel's Home tab gets a tile with
  the credits left on your plan, read from Higgsfield's MCP server with your own account (no API key). When its
  balance tool gives the monthly allowance, the tile also shows how much of the month is used and when it renews.

**Settings**
- **Settings in three pages.** General, Connections and Keys, instead of one long list. Each service on Connections is
  one line saying how it stands, and opens when you click it. Start with Windows, Sounds and the alerts are now in
  Settings as well as the menu. Buttons and choices use Capsule's own look instead of grey Windows controls.
- **Calendar choices** in Settings use Capsule's own small boxes.

**Fixes**
- **Sessions keep their project's name.** A session that moved into a subfolder no longer takes that folder's name
  in its row and its alerts.
- **Smoother tabs.** The panel's header stays put when you switch tabs, and a taller tab shows in full at once.
- **Readable limit labels.** "high" and "near limit" are solid amber, easy to read over the see-through glass.

## v1.12.0

**The panel**
- **Tabs in the panel.** One group of tiles at a time, from a row of icons under the header: Home (Claude, Codex,
  Needs you, Ask Claude and sessions), Calendar, Weather, Music, Focus, Clipboard, Shelf and Ideas. **Open panel
  with** now picks the tab it opens on.
- **A bigger Music tab.** Large artwork, the tile tinted with the artwork's colour, a wavy progress line while the
  song plays, and larger controls.
- **Cleaner tiles.** Ask Claude is a plain search bar with its keys at the end, and "high" or "near limit" is an amber
  chip under the limit's name instead of wrapping beside the number.

**The capsule**
- **News beside the capsule.** A song that starts, text copied from the screen, or the mic going on or off appears for
  a moment in a pill that grows out of its ring, instead of a Windows notification.
- **Slim capsule.** An option in Settings turns the capsule into a thin line on the screen edge until you point at it.
- **Mute your microphone from anywhere.** Ctrl+Alt+M mutes or unmutes it in every app, and the capsule shows a red
  Muted ring while it's off.

**New tools**
- **Ask Claude from the panel.** Type a prompt in the new box and press Enter for a Claude chat, or Ctrl+Enter for a
  Claude Code session. The Claude app opens with the prompt filled in, ready for you to send.
- **Copy text from the screen.** Capture has a **Copy text** mode: drag over an area and its text is copied, read by
  Windows' own text recognition, offline. The capture preview has **Copy text** too, for a whole scrolled page.
- **A new capture window.** Its three modes side by side with an icon and key each: Screenshot (S), Whole page (W)
  and Copy text (T).

## v1.11.0

**Usage**
- **Usage by project.** On the Usage page, switch the legend between models and projects to see which projects use
  the most tokens.
- **API value.** The Usage page estimates what your tokens would cost at listed API prices. Hover it for the split.
  When your logs start later than the page, it says where they start, such as "since Oct 17".
- **Limit reset alerts.** Capsule tells you when a usage limit it warned you about has reset.
- **Clearer usage.** Tiles say "73% used", and flag higher levels in words: "high" from 50%, "near limit" from 70%.

**Claude Code and Codex**
- **Sessions turn to working when you answer.** Approve from the capsule and the ring shows Claude working at once.
- **Long waits stay waiting.** A session waiting on you no longer turns idle after 30 minutes, so the prompt cache
  warning reaches you.
- **Answer with the keyboard.** The panel shortcut opens a waiting request. Tab moves between the buttons, Enter
  presses one, and Esc closes the card.
- **See whether hooks reach Capsule.** The tray menu shows the last Claude event and Codex request, or what to do
  if nothing has arrived.
- **Hooks stay connected when you move Capsule.** The hook now runs from a fixed folder under your user profile.
  Codex asks you to trust the new hook path once.
- **Know when a long turn ends.** Turn on **Notify when long turns finish** in the menu for a notification when a
  Claude Code turn of five minutes or more finishes.
- **Allow once.** Approval cards say **Allow once**, so it's clear the approval is for that one request.
- **Choose how Claude renews its sign-in.** Settings can turn off background renewal. A renewal that runs over a
  minute is stopped.

**Everywhere else**
- **Click an alert to open Capsule.** Usage and session alerts open the panel. Attention chimes stay quiet while
  you're looking at the app that asked.
- **Weather works.** Finding a place and the forecast failed with "The weather service sent something Capsule
  couldn't read". Fixed.
- **GitHub checks take a link.** Paste the repository's GitHub link as well as `owner/repo`.
- **Clipboard history starts off** on new installs. Turn it on in Settings. Rows say "Copied" when you click them.
- **The Shelf lights up** with "Drop to add" while you drag files over it. Captures a crash left behind are cleaned
  up after a day.
- **Scoop updates.** For Scoop installs, the update notice copies `scoop update capsule`.
- **Fixes:** a module that fails no longer stops the rest of the panel from updating, and the log names where an
  error happened. **Turn off** in the Weather and GitHub settings is hidden when there's nothing to turn off.
- **A new README**, organised around how you use Capsule.

## v1.10.0

- **Weather in the panel.** Pick a place in Settings to see the weather now, the next 6 hours and the next 4 days.
  Choose °C or °F, and put Weather first with **Open panel with**. It's off until you pick a place, and Capsule
  never asks Windows for your location.
- **Volume next to the music.** The Music tile has a mute button and a volume slider for your speakers or
  headphones. It follows changes you make elsewhere in Windows.
- **Clipboard categories.** Filter copies with **All**, **Links**, **Images**, **Code** or **Text**. Code shows in a
  monospace font, and colours keep their swatches under **Text**.

## v1.9.0

- **Needs you.** A panel tile lists the Claude and Codex requests waiting on you, with **Review** to answer each one.
  It moves to the top while a request is waiting. In Settings, you can also have it watch one public GitHub
  repository and list pull requests whose checks failed, with **Open run**.
- **File shelf.** Drag files over the capsule to open the panel, and drop them on the **Shelf** tile. Then drag one or
  all of them into another app as copies. **Keep on shelf** in the capture preview adds the image, including any
  crop. The shelf clears when Capsule exits.
- **Choose what opens first.** In Settings, **Open panel with** puts Calendar, Clipboard or Needs you at the top of
  the panel.
- **Heads-ups from your sessions.** A notification when a Claude Code session's context passes 90%, before Claude
  compacts it, and when a session waiting on your answer has 5 minutes left on its prompt cache, so you can answer
  before it has to re-read everything. Both follow the **Limit alerts** switch. At the break, Capsule shows only
  warnings that still apply, with the current context and cache time.
- **Codex's context, too.** The Codex card now shows your latest Codex chat, its model and how full its context
  window is ("GPT-5 Codex · ctx 34%") once that chat records a token count.
- **Longer page captures.** After two consistent wheel samples, scrolling capture can move about 40% of the
  selection between screenshots. It uses single notches if the measured scroll distance per notch changes.
  It also goes back to the top in bigger steps.

## v1.8.0

- **Screenshots and whole webpages.** Capture an area of the screen, or a whole scrolling page in Chrome or Edge,
  from the panel's camera button, Capsule's menu or **Ctrl+Alt+S**. Check and crop it in the preview, then
  **Copy** or **Save PNG**. A fixed header or footer appears once, and a page you're far down is captured from where
  it is. Move the pointer off the page to pause; **Stop** keeps what's captured so far.
- **Context and cache for each session.** Every live Claude Code session in the card and the panel now shows how full
  its context window is and how long its prompt cache stays warm: "Opus 4.8 · 1.2M tokens · ctx 64% · cache 41m". The
  context turns amber from 80%; the cache shows "cache cold" once it has likely expired. The cache time is an
  estimate (an hour on a Claude plan, 5 minutes with an API key); hover it for how it's worked out.
- **Images in the clipboard history stay small.** Up to 5 images and 32 MiB in all; a copied image over 16 million
  pixels isn't kept. Thumbnails no longer hold on to the full-size image.

## v1.7.2

- **Connecting Google Calendar is quicker.** Click **Get link** in Settings: Google Calendar opens, and Capsule saves
  the calendar's secret address as soon as you copy it there. No pasting, no Save. For 5 minutes it looks at what you
  copy for that address only.
- **The secret address stays out of the clipboard history.** Anyone with it can read your calendar, so Capsule never
  keeps it in the Clipboard tile.

## v1.7.1

- **Smoother cards.** The hover card now unfolds, folds and glides between rings at 60 frames a second, in step with
  its blur, and opens a little sooner when you rest on a ring. The panel slides at 60 too.
- **A heatmap of your usage.** The Usage page now shows the last 26 weeks as a grid of days, shaded by tokens, like
  Claude Code's `/stats`, with ‹ › to look further back. Under it: tokens per active day, active days, your current and
  longest streak, your most active day and your favourite model. The pace lines, the per-model totals and Details
  stay.
- **Focus from the capsule.** Hover the Focus ring for a card with Pause, Skip and Stop. **Start focus** is in
  Capsule's menu.
- **Focus survives a restart.** The timer picks up where it was when Capsule starts again. A part that ran out while
  Capsule was closed (in the last 10 minutes) ends as it would have, and the next one starts.
- **Quiet while focusing.** During focus, Capsule's own sounds and limit alerts wait for the break, then come as one
  note: "While you focused: 2 requests needed you, 1 session finished." The rings still glow and spin. Turn it off in
  Settings, under Focus lengths.

## v1.7.0

- **Choose your rings.** Settings (⚙ in the panel) has a switch for each ring: Claude, Codex, Calendar, Music and
  Focus. A ring that's off leaves the capsule and the panel, and Capsule stops checking it; its alerts and sounds stop,
  and any request it would hold goes to the Claude or Codex app as if Capsule weren't there. One ring always stays on.
- **Model and tokens for each session.** Each session row shows its model and the tokens it has used so far, counted
  as the Usage page counts them: "Opus 4.8 · 1.2M tokens".
- **Focus timer.** 25 minutes of focus, a 5-minute break, and a 15-minute break after every four. While it runs, a
  Focus ring counts down in the capsule, red while you focus and green on a break; a sound and a notification mark
  the end of each part. Start, pause, skip and stop from the Focus tile in the panel; change the lengths in Settings.
- **Clipboard history.** The panel's Clipboard tile keeps your last 25 copies: text, links (shown by host and path,
  without tracking codes), colours with a swatch, and screenshots with a thumbnail. Filter by kind, and click one to
  copy it again. Kept in memory only, never saved or logged, and copies that password managers mark as private are
  skipped. Turn it off in Settings.
- **Lighter when idle.** The capsule is no longer redrawn every 5 seconds when nothing on it changed, and a paused
  player is checked every 3 seconds instead of every second.
- **How long you'll be locked out.** When a limit will fill before it resets, the hover card says for how long:
  "At this pace: full at 4:10 PM · locked 41 min".
- **Even pace while there's no forecast yet.** Before Capsule has seen enough of a limit rise to forecast it, the
  hover card compares your use with spreading the limit evenly over its window: "81% of the window gone · 1.1× even
  pace". Above 1.0×, keeping up the same average would use it up before the reset.

## v1.6.0

- **Review edits and plans from the capsule.** A file edit shows its change line by line, red for what's taken out and
  green for what's put in; a new file shows all of its lines. A plan shows in full, with its headings, lists and code.
  Allow or deny an edit, approve a plan, or type feedback and send Claude back to planning. Anything too long to show
  whole still goes to Claude's own prompt.
- **Richer session rows.** Each session shows the start of your last prompt and what Claude did last, such as
  "Edited middleware.ts".
- **Sounds.** A chime when a session needs you, a softer one when it finishes. Untick **Sounds** in the menu to turn
  them off.
- **The Codex ring pulses amber again** while Capsule holds a Codex / Work request. It had stopped since requests came
  to the capsule.
- **Usage history counts more carefully.** A forked Codex chat's copied turns count once, while separate chats with
  turns of the same size each count; archived Codex chats are counted; archiving a chat no longer counts it twice; and a
  log that is busy during the first count keeps its older days, however long it stays busy.
- **Forecasts hide when the numbers are stale.** After a failed usage check, the hover card and the Usage page show no
  "full at" forecast until fresh numbers arrive.

## v1.5.0

- **Music on the notch.** Show Spotify and YouTube Music playback through Windows media sessions, with artwork,
  track details, progress, previous/play/pause/next, and a source switcher on the hover card and full panel.
  Browser players use their browser's name. No extra sign-in, API key, or saved listening history. The Music cell
  shows only while something plays (and for 2 minutes after a pause).
- **Usage history.** Click the Claude or Codex tile for tokens per day by model, for a week, a month or a year, read
  from the logs Claude Code and Codex already write on your PC. Cache reads are shown apart, in Details.
- **Pace.** The hover card and the Usage page say when a limit will be full at the current pace, or about how full
  it'll be at its reset.
- **Limit alerts** at 80% and 95%, and when you're on pace to run out before the reset. Untick **Limit alerts** in
  the menu to turn them off.
- **Install with Scoop**: `scoop bucket add capsule https://github.com/vorgtrom/scoop-capsule`, then
  `scoop install capsule/capsule`. It picks up each new release by itself.

## v1.4.1

- **Connect to Codex / Work** now refuses an install folder whose path holds `&`, `<`, `>`, `(`, `)`, `@`, `^` or `|`,
  and says why. Windows' `cmd`, which launches the hook, misreads those: in a folder such as `Capsule (1)` the hook
  failed without a word and Codex asked as usual, and a `&` split the path into two commands. Rename the folder and
  connect again.
- A release whose version has no section here now publishes with GitHub's list of merged pull requests, instead of
  failing.
- README: Codex on **Full access** never asks, so nothing reaches the capsule; uninstalling now covers Codex; what
  the Codex connection reads and changes.

## v1.4.0

- Connect Codex and local ChatGPT Work to approve commands and answer questions from the Codex ring.
- Command cards show the command, working folder and reason. Choose Allow, Deny, or Answer in Codex / Work.
- Answer with an option or type your own text. Free-text-only questions also work.
- Claude and Codex requests use separate queues. Stale card actions cannot affect another request.
- Connect backs up the host's hooks.json and preserves other hooks. Review and trust Capsule's hooks in the host,
  then start a new local chat.
- Existing timeout and foreground-window fallbacks apply. File edits, plans, secret questions and wider grants
  stay in the host. Cloud orchestration and ordinary ChatGPT web chats are outside this connection.

Question answers reach the model as hook feedback, rather than a native structured answer record. Command
decisions run before the host's normal approval reviewer. See the README for setup and limits.

## v1.3.0

**Usage you can trust at a glance.**

- The ring and the panel show whichever limit is closest to full. A weekly limit at 99% can no longer hide behind a
  5-hour session at 10%. The tile names the limit it shows.
- Each usage tile says where its numbers came from and how old they are, such as "API · 2 min ago" or "Logs · 3 hr
  ago". Numbers from Codex's logs, or kept after a failed check, dim once they're over ten minutes old.
- The first launch asks whether Capsule should start with Windows. **No** is the default; change it later in the menu.
- The calendar link option now says it's read-only: no Google Tasks, and no adding, editing or deleting events.
- Usage bars keep their proportions when the panel scrolls, and pages stay inside the panel's rounded corners.

Includes everything in v1.2.1 and v1.2.2.

## v1.2.2

**Settings stay open while you copy things.**

- Settings, and an open add or edit form on the month page, stay open when you switch to another app, so you can copy
  a Notion token or a Google client ID without losing what you typed. **Esc** and **Back** still close them.
- The panel, settings and month page fit your screen and scroll when they're taller. Their headers stay in view.

## v1.2.1

**Safer approvals.**

- The capsule only offers **Allow** for what it can show in full: Bash and PowerShell commands up to 4,000 characters,
  and Claude's questions. File edits, plans, other tools, longer commands, and commands with hidden control
  characters go to Claude's own prompt instead, so you never approve something you couldn't see.
- Hover a command for its exact text, spaces and line breaks included. **Always allow** shows the full rule it would
  add, in a scrollable box.

## v1.2.0

**Update notices.**

- A downloaded Capsule checks once a day whether a newer release is out. When one is, you get a balloon and the
  menu's first item opens its download page. **Check for updates** in the menu turns this off. It asks GitHub only
  for the newest version number and sends nothing about you.
- Builds from source are labelled "dev" and never check; you update them with `git pull`.

## v1.1.0

**The month page, faster to use.**

- Keys: ← → move a day, ↑ ↓ a week, Page Up and Page Down change the month. In the add or edit form, **Enter** saves
  and **Esc** cancels.
- A row's pencil and bin appear when you hover it.
- An edited event shows its new title and times at once, and goes back if Google refuses.
- If the Google Tasks API is off in your Cloud project, the page says to turn it on, instead of asking you to sign in
  again.
- Ticking a task while a form is saving no longer closes the form.

## v1.0.0

**The first downloadable release.**

- **Usage:** a ring each for Claude Code and Codex on the edge of your screen, with every limit and when it resets on
  hover.
- **Claude Code sessions:** see when one is working or waiting on you, and answer Claude's questions and permission
  prompts from the capsule.
- **Google Calendar:** your next event on the capsule, today's and tomorrow's events and tasks in the panel and on
  hover, and a month page where you add, edit and delete events and Google Tasks.
- **Ideas:** jot an idea with **Ctrl+Alt+N** and it lands in your Notion database.
- Every release is built and tested on Windows by GitHub, with the zip's SHA-256 next to it.
