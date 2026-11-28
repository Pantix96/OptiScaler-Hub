---
name: OptiScaler Hub
description: Dark Windows desktop tool (WPF) where green and red light falls on a shelf of framed game covers.
colors:
  ground: "#050607"
  ink-white: "#F5F5F7"
  smoke-glass: "#0A0C0EB3"
  smoke-solid: "#0A0C0E"
  menu-glass: "#0A0C0EF2"
  edge: "#FFFFFF21"
  raised: "#FFFFFF1A"
  chosen: "#FFFFFF26"
  hover: "#FFFFFF33"
  hover-soft: "#FFFFFF1F"
  sub: "#B9BEC4"
  muted: "#9AA0A6"
  field-edge: "#8E8E93"
  green: "#76B900"
  green-ink: "#0B1A00"
  green-deep: "#1D2E12"
  green-deep-hover: "#27401A"
  green-line: "#3E5F17"
  green-text: "#8FD61F"
  status-green: "#8FD61F"
  camp-red: "#ED1C24"
  error-red: "#FF8A80"
  xess-blue: "#9CC7EE"
  amber: "#FFB547"
  amber-edge: "#FFB54780"
  scrim-center: "#00000099"
  scrim-rim: "#00000073"
  cover-chip: "#000000CC"
  switch-rail: "#3A3A3C"
  placeholder-glyph: "#5C6166"
typography:
  display:
    fontFamily: "Segoe UI Variable Display, Segoe UI"
    fontSize: "28px"
    fontWeight: 600
  headline:
    fontFamily: "Segoe UI Variable Display, Segoe UI"
    fontSize: "18px"
    fontWeight: 600
  title:
    fontFamily: "Segoe UI"
    fontSize: "14px"
    fontWeight: 600
  body:
    fontFamily: "Segoe UI"
    fontSize: "13px"
    fontWeight: 400
  label:
    fontFamily: "Segoe UI"
    fontSize: "12px"
    fontWeight: 600
  mark:
    fontFamily: "Segoe UI"
    fontSize: "11px"
    fontWeight: 600
rounded:
  mark: "6px"
  chip: "7px"
  cover: "9px"
  button: "10px"
  bar: "12px"
  panel: "14px"
spacing:
  xs: "4px"
  sm: "8px"
  md: "12px"
  card-gap: "14px"
  lg: "20px"
  page: "26px"
components:
  button-quiet:
    backgroundColor: "{colors.raised}"
    textColor: "{colors.ink-white}"
    typography: "{typography.body}"
    rounded: "{rounded.button}"
    padding: "7px 14px"
  button-quiet-hover:
    backgroundColor: "{colors.hover}"
  button-quiet-danger:
    backgroundColor: "{colors.raised}"
    textColor: "{colors.error-red}"
    rounded: "{rounded.button}"
    padding: "7px 14px"
  button-solid:
    backgroundColor: "{colors.green}"
    textColor: "{colors.green-ink}"
    typography: "{typography.label}"
    rounded: "{rounded.button}"
    padding: "7px 14px"
  button-solid-disabled:
    backgroundColor: "{colors.raised}"
    textColor: "{colors.muted}"
  button-primary:
    backgroundColor: "{colors.green-deep}"
    textColor: "{colors.green-text}"
    rounded: "{rounded.button}"
    padding: "7px 14px"
  button-primary-hover:
    backgroundColor: "{colors.green-deep-hover}"
  button-icon:
    backgroundColor: "transparent"
    textColor: "{colors.muted}"
    rounded: "{rounded.button}"
    padding: "8px"
  button-icon-hover:
    backgroundColor: "{colors.hover-soft}"
  tab:
    backgroundColor: "transparent"
    textColor: "{colors.muted}"
    typography: "{typography.label}"
    rounded: "{rounded.button}"
    padding: "5px 14px"
  tab-chosen:
    backgroundColor: "{colors.chosen}"
    textColor: "{colors.ink-white}"
  field:
    backgroundColor: "{colors.raised}"
    textColor: "{colors.ink-white}"
    typography: "{typography.body}"
    rounded: "{rounded.button}"
    padding: "5px 8px"
  panel:
    backgroundColor: "{colors.smoke-glass}"
    textColor: "{colors.ink-white}"
    rounded: "{rounded.panel}"
    padding: "20px"
  bar:
    backgroundColor: "{colors.smoke-glass}"
    rounded: "{rounded.bar}"
    padding: "4px"
  choice:
    backgroundColor: "{colors.smoke-glass}"
    textColor: "{colors.ink-white}"
    rounded: "{rounded.panel}"
    padding: "10px 14px"
  choice-checked:
    backgroundColor: "{colors.green-deep}"
  tech-mark:
    backgroundColor: "transparent"
    textColor: "{colors.sub}"
    typography: "{typography.mark}"
    rounded: "{rounded.mark}"
    padding: "0 7px 1px 6px"
  menu:
    backgroundColor: "{colors.menu-glass}"
    textColor: "{colors.ink-white}"
    rounded: "{rounded.panel}"
    padding: "5px"
---

# Design System: OptiScaler Hub

Platform note: this is a WPF app, not web. Sizes are device-independent pixels (written `px` above). Alpha colors are written in CSS order `#RRGGBBAA`; XAML writes the same value as `#AARRGGBB` (smoke-glass is `#B30A0C0E` in `app/Main.xaml`). Sources of truth: `Window.Resources` in `app/Main.xaml` and the static brushes of `GameRow` in `app/App.cs`.

## Overview

**Creative North Star: "Zwei Lager, ein Regal" (Two Camps, One Shelf)**

The window is a dark room. Green light enters from the top left, red light from the bottom right, and the centre stays dark. The light is a supplied raster image (`app/hintergrund.png`, provenance in `app/hintergrund.png.txt`), embedded in the exe and stretched to fill; a radial black overlay darkens it, 60 % in the centre and 45 % at the rim. If the image is missing, the near-black window ground remains. Dialogs carry no image: they are plain smoke-solid.

Everything the user reads sits on smoke glass: black at 70 % with a 1 px white edge at 13 %. The game covers are the only saturated objects in the room. Color outside the covers carries meaning and nothing else. Density is medium: a shelf of framed covers, a head bar in one piece, and settings as a stack of glass panels.

The user rejected three outcomes, and they bound the system: too much glow (text must stay legible everywhere), too crowded (few marks, no fact shown twice), too plain (the look must be clearly its own).

**Key Characteristics:**
- Near-black ground, green and red light as backdrop only, never as a surface fill.
- Smoke glass with a hairline edge for every surface that carries text.
- Framed covers: the picture sits inset inside a glass frame.
- Small state dots and outlined marks instead of filled color chips.
- One motion curve, transform and opacity only.

## Colors

A neutral dark room with four meaning colors; saturation belongs to the covers and to state.

### Primary
- **Camp Green** (`green`): DLSS and Streamline marks, state "up to date", the filled main action, focus edge of text fields, the checked choice edge, switch on, progress bar, selection ring on a cover.
- **Green Ink** (`green-ink`): text on Camp Green.
- **Deep Green** (`green-deep`, hover `green-deep-hover`, edge `green-line`, text `green-text`): the quiet form of the main action (save, apply, dialog OK) and the checked choice card.
- **Status Green** (`status-green`): the brighter text green for a new version number in a before-and-after line.

### Secondary
- **Camp Red** (`camp-red`): the FSR dot. Used only as a small dot.
- **Error Red** (`error-red`): error text, the state dot for error or missing folder, and the label of remove, discard and uninstall buttons. It is the light red that stays legible as text on glass.

### Tertiary
- **XeSS Blue** (`xess-blue`): the XeSS dot.
- **Amber** (`amber`, resting edge `amber-edge`): update available and warnings. Work in progress is white, not amber. A card with an update has the amber edge at 50 % at rest.

### Neutral
- **Ground** (`ground`): window background behind the image.
- **Ink White** (`ink-white`): primary text, focus ring, switch knob.
- **Sub** (`sub`): secondary text on glass (counts, paths, mark labels, version numbers).
- **Muted** (`muted`): hints, row labels, unselected tabs, idle icons; also the grey state "not installed / not checked".
- **Smoke Glass** (`smoke-glass`), **Smoke Solid** (`smoke-solid`), **Menu Glass** (`menu-glass`): surfaces over the image, dialog ground, and the nearly opaque menu that lies over covers.
- **Edge** (`edge`): 1 px edge of every glass surface and all divider lines.
- **Raised / Chosen / Hover** (`raised`, `chosen`, `hover`, `hover-soft`): white at 10 %, 15 %, 20 % and 12 % for quiet buttons, the chosen tab, and hover.
- **Field Edge** (`field-edge`): text field border; brighter than Edge because a field border needs 3:1.
- **Cover Chip** (`cover-chip`): black at 80 % behind badges and dots that sit on a cover.
- **Scrim** (`scrim-center`, `scrim-rim`): the radial darkening over the backdrop.

### Named Rules
**The Camp Color Rule.** Green = DLSS, Streamline, up to date, main action. Red = FSR, remove, error. Blue = XeSS. Amber = update available. Grey = not installed. No color is used for decoration.

**The Never-Green Rule.** Remove, discard and uninstall are never green. They are a quiet button with Error Red text, and "Abbrechen" is the default button.

**The Glass Under Text Rule.** Text never lies directly on the lit part of the backdrop. A line that would sit on a light path gets a smoke-glass bar; where that is not possible it uses Ink White, never Muted.

## Typography

**Display Font:** Segoe UI Variable Display (falls back to Segoe UI)
**Body Font:** Segoe UI
**Icon Font:** Segoe MDL2 Assets (the Windows system icon font)

**Character:** The native Windows voice. Hierarchy comes from SemiBold against Regular and from white against grey, with a small size range (11 to 28).

### Hierarchy
- **Display** (600, 28): page title, used once per page ("Einstellungen").
- **Headline** (600, 18; 20 in a dialog heading; 17 for the app name): game name on the game page, app name in the head row. Display family.
- **Title** (600, 14; 16 for a section heading inside a tab): heading of a panel or settings card.
- **Body** (400, 13): running text, hints (in Muted), values, menu entries. SemiBold 13 for button labels and the game name on a card.
- **Label** (600, 12): tabs, small buttons, the status word. Regular 12 for the count line, paths, row labels and status text.
- **Mark** (600, 11): technique marks, launcher badge. Regular 11 for a note under a card.

### Named Rules
**The Two Weights Rule.** Only Regular and SemiBold. No uppercase labels, no letter-spacing.

## Layout

Main window 1060 x 700, minimum 780 x 520. Page margin 26 left and right, 16 to 18 on top. A thin status row closes every page: 1 px top line, state dot (7), state word, status text, and a 3 px progress bar on the right.

- **Game list:** one head row (app name left, head bar centred, main action right), below it a count bar, then a wrapping shelf of cards. Card width follows the window: target 150 (compact), 192 (normal) or 250 (large), stretched so the row ends flush with the head row. Gap 14 across, 16 down. Cover ratio 178:248. When the head row gets too narrow, the head bar moves under the app name. With a selection, a selection bar replaces the count bar.
- **Game page:** two columns. Left, 220 wide: framed cover (284 high) and a glass panel with name and folder. Right: two equal panels "Status" and "Erkannte Dateien" (gap 12), the tab bar, then scrolling tab content. Below a page height of 560 the left column and the two panels drop out and the head shows a small cover (30 x 42), name and sub line in one row.
- **Settings:** one column of glass cards, 12 apart, padding 20. Each card: title and hint on the left, one control on the right.
- **Dialogs:** margin 20, buttons right-aligned at the bottom, 8 apart, main action first.

Spacing steps in use: 4, 8, 12, 14, 20, 26.

## Elevation & Depth

Depth comes from tonal layering: backdrop image, scrim, smoke glass, then white tints for raised and chosen parts. Surfaces are flat at rest. Shadow appears in two places only, and each shadow is drawn on its own layer behind the content so text stays sharp.

### Shadow Vocabulary
- **Cover lift** (`DropShadowEffect BlurRadius=20 ShadowDepth=6 Direction=270 Opacity=0.8`, black): under a cover while the card is hovered or has keyboard focus; fades with the lift.
- **Menu** (`DropShadowEffect BlurRadius=14 ShadowDepth=4 Opacity=0.5`): under the context menu.

### Named Rules
**The Lift Rule.** On hover or keyboard focus only the picture rises inside its frame (4 px up, scale 1.03, shadow in), and the card edge takes the state color. Pressed: scale 0.98. The frame itself does not move.

**The Transform Only Rule.** Motion uses RenderTransform and Opacity, never layout. One curve, a strong ease-out without overshoot (KeySpline 0.23, 1, 0.32, 1): 200 ms for lift, 150 ms for press, 220 ms for appearing (fade in, slide up 6 to 8 px, cards staggered by 30 ms; dialogs grow from 0.97). The switch knob slides 16 px in 150 ms.

## Shapes

Rounded rectangles throughout, with a fixed ladder: panels, cards, choice cards and menus 14; bars (head bar, tab bar, name panel) 12; buttons, text fields, count bar, warning and tip boxes 10; cover and menu entry 9; badges and file marks 7; technique marks 6. A nested shape always has the smaller radius: a cover (9) in its frame (14), a tab (10) in its bar (12). Circles are used for state dots, the select check and the switch.

Every glass surface has a 1 px edge. The keyboard focus ring is 2 px Ink White, 3 px outside the control (radius 12 on buttons, 17 on cards); it shows for keyboard focus only.

## Components

### Buttons
Calm rounded rectangles; only the main action is colored.
- **Shape:** radius 10, padding 14 x 7, SemiBold, hand cursor.
- **Quiet:** Raised background, Ink White text. Hover: white 20 %. Pressed: opacity 0.7. Disabled: opacity 0.4. The default for every secondary action. Small form: 12 px text, padding 12 x 5.
- **Solid (main action):** Camp Green with Green Ink text ("Alle aktualisieren", "Auswahl aktualisieren", "Laden", confirming a dialog). Hover lightens with white 12 %, so green stays green. Disabled: Raised background with Muted text, not faded green.
- **Primary (quiet main action):** Deep Green, 1 px Green Line edge, bright green text ("Speichern", "Tipp übernehmen", dialog OK). Hover: slightly lighter deep green.
- **Danger:** Quiet button with Error Red text ("Entfernen", "Verwerfen", "Deinstallieren").
- **Icon:** transparent, Segoe MDL2 glyph at 12 to 14, Muted, padding 8, hover white 12 %. Every icon button has a tooltip and an automation name.
- **Action pill on a card:** a Solid button that appears only when there is something to do: "Laden" (green) or "Installieren" (white 15 % with white text). The state itself is shown by the dot.

### Tabs and bars
- **Bar:** smoke glass, edge, radius 12, padding 4. The head bar holds the launcher tabs, a 1 px divider and three icon buttons in one piece. Too narrow: the tabs scroll sideways.
- **Tab:** transparent, Muted, 12 px SemiBold, padding 14 x 5. Chosen: white 15 % with Ink White text. The same style serves segmented choices (card size).

### Marks
- **Technique mark:** outlined, never filled. 1 px edge, radius 6, a 6 px dot in the camp color and an 11 px SemiBold label in Sub.
- **File mark:** the same idea one step larger (radius 7, 12 px): dot, name in SemiBold, version in Sub.
- **State dot:** 9 px dot on an 18 px black-80 % disc on the cover; 7 px in the status row.
- **Launcher badge:** black 80 %, radius 7, 11 px SemiBold.

### Cards / Containers
- **Panel:** smoke glass, 1 px edge, radius 14. Padding 20 for settings cards, 16 x 12 for the game page panels.
- **Game card:** glass frame, radius 14, 8 px inset; cover radius 9 with badge top left and state dot plus "…" button top right; below, the name (two lines reserved), then one row of technique marks. Edge at rest is white 13 %, or amber 50 % when an update is available. No shadow at rest.
- **Warning and tip boxes:** radius 10, 1 px border in Amber (warning, amber text) or Green Line (tip), padding 14, no fill.
- **Count bar:** glass, radius 10, min height 28, 12 px text in Sub; display only.

### Inputs / Fields
- **Text field:** Raised background, 1 px Field Edge border, radius 10, padding 8 x 5. Keyboard focus: border turns Camp Green. Read-only: opacity 0.5. Disabled: 0.4.
- **Choice card (radio):** glass, edge, radius 14, padding 14 x 10. Hover: Raised. Checked: Deep Green fill with Camp Green edge.
- **Switch:** rail 36 x 20, knob 14. Off: rail `switch-rail`, white knob. On: Camp Green rail, black knob, knob slides.

### Navigation
- Three pages in one window (list, game page, settings), no sidebar. "Zurück" is a small Quiet button with an arrow glyph at the top left; Esc does the same.
- **Context menu:** menu glass, edge, radius 14, padding 5, soft shadow. Entry: 13 px, padding 12 x 8, radius 9. Highlight: white 15 % plus a 3 px green bar at the left. Checked entries show a green check at the right.
- **Scrollbar:** 8 px wide, thumb white 20 %, radius 4, no track and no arrows.

### Dialogs
Own window with a dark title bar, smoke-solid ground, no image. Content appears from scale 0.97. Destructive questions follow the Never-Green Rule.

## Do's and Don'ts

### Do:
- **Do** put every block of text on smoke glass (black 70 %, 1 px white-13 % edge) or on the dialog ground.
- **Do** keep the radius ladder: 14 panels and cards, 12 bars, 10 buttons and fields, 9 covers.
- **Do** use color only by the Camp Color Rule, and show state as a dot plus words (tooltip, automation status), never by color alone.
- **Do** show an action on a card only when there is something to do.
- **Do** give every icon button a tooltip and an automation name, and keep the white focus ring for keyboard focus.
- **Do** animate with RenderTransform and Opacity only, on the one ease-out curve.

### Don't:
- **Don't** put text, logos or brand marks of NVIDIA, AMD or other apps into the backdrop or the chrome.
- **Don't** make remove, discard or uninstall green, and don't make them the default button.
- **Don't** fill technique marks with color; the dot carries the camp color.
- **Don't** add glow, bloom or colored shadows; text must stay legible everywhere.
- **Don't** show the same fact twice on one surface.
- **Don't** place Muted text directly on the backdrop without glass.
- **Don't** animate layout properties (size, margin).
