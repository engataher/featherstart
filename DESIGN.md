# UI design spec

Native Windows 11 utility, one window, light and dark themes that follow the Windows setting.
Rule for every decision: it should look like a careful person built it for themselves. No gradients,
no glass, no emoji, no sparkles, no "Boost!" copy.

## Tokens

| Token | Light | Dark | Use |
|---|---|---|---|
| Bg | #F3F3F1 | #1C1C1B | Window background (warm neutral, not pure grey) |
| Surface | #FFFFFF | #262625 | Cards, dialog |
| SurfaceHover | #F5F5F3 | #2E2E2D | Row hover, keycaps |
| Selected | #E6F0EC | #213A33 | Selected row |
| Stroke | #E3E3E0 | #363634 | Card and control borders |
| Divider | #EDEDEA | #30302F | Row separators |
| Text | #1C1C1A | #F2F2F0 | Primary text |
| TextSub | #5E5E5A (6.4:1 on Surface) | #B4B4AE (8.1:1) | Secondary text, labels |
| TextMuted | #8A8A85 | #85857F | Non-essential only ("Not running") |
| Accent | #1F6F5C pine (white text 6.1:1) | #5FC4A6 (on-accent #0E2620, 8.9:1) | Primary action, switches on, bar |
| Warn | #A15C07 | #E0A23A | Memory bar 75-90% |
| Danger | #B42318 (white 6.5:1) | #C4392B (white 4.9:1) | Destructive buttons, bar above 90% |
| DangerText | #B42318 | #FF8A7A | "End" text button |

Single accent (pine green) instead of Windows blue, so the app has its own identity without shouting.

Type: Segoe UI Variable (falls back to Segoe UI). 12 caption, 13 secondary, 14 body, 15 app title,
20 dialog title, 34 memory figure. Weights 400 and 600 only. Numbers use tabular figures.

Spacing on a 4 px grid: 4, 8, 12, 16, 20, 24, 28. Radii: 4 controls, 6 banners and toasts, 8 cards,
10 pills and switch tracks (Windows 11 values).

## Layout (1040 x 700, min 820 x 560)

1. Header: app icon 20 px, name, "Administrator" pill when elevated.
2. Admin banner (amber, only when some startup items belong to all users and the app is not elevated).
3. Memory card: "Memory" label, free GB in 34 px, 8 px usage bar, "x of y GB in use" detail.
   Right column: primary "Free memory" (40 px tall), keycap hint "or press Ctrl Alt M",
   secondary "Unload local AI models".
4. Pivot tabs "Starts with Windows 20" / "Running now 54" with a short accent underline; filter box at right.
5. List card with a column header row. Rows 56 px: real app icon 24 px (letter tile if none),
   name + secondary line, memory, On/Off switch. Running rows add a 64 px memory bar and an
   "End" text button that appears on hover or selection (Delete key also works).
6. Footer: "Open at sign-in and stay in the tray" switch, status text at right.

## Components

- Primary button: Accent fill, on-accent text, 600 weight, radius 4, 36 px (40 for the main action).
  Hover AccentHover, pressed 82% opacity, disabled 45% opacity, keyboard focus 2 px ring offset 3 px.
- Secondary: Surface fill, 1 px Stroke, Text. Hover SurfaceHover.
- Danger: Danger fill, white text. Only inside confirmation dialogs.
- Text button (End): no fill, DangerText, hover DangerSoft fill.
- Switch: 40 x 20 track, 12 px thumb that grows to 14 on hover, 120 ms slide. Off = outlined, on = Accent.
  Label "On"/"Off" beside it, as in Windows Settings.
- Memory bar: 8 px, radius 4, track colour Track. Fill colour moves Accent -> Warn (75%) -> Danger (90%).
- Confirmation dialog: in-window, dimmed backdrop, 440 px card, title, plain explanation, list of what
  will be affected, Cancel + named destructive action ("End app", not "OK").
- Toast: bottom centre, inverted colours, fades out after 4 s. When the window is hidden, a Windows
  notification is used instead.

## States

- Empty list: one centred line ("No apps match "x"").
- Busy: action button text changes ("Freeing...", "Checking...") and the button is disabled.
- Errors: toast with the reason in plain words; switch springs back to its previous position.
- Not elevated and an all-users item is toggled: switch springs back, banner explains, one button fixes it.

## Copy

Plain, short, specific, no exclamation marks. Say what happened with a number ("Freed 2.8 GB").
Do not over-claim: freeing memory makes room now; apps take back what they actually need.
