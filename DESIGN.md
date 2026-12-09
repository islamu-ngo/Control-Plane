<!-- ABOUTME: Canonical visual and interaction contract for the private ISLAMU Control Plane operator UI. -->
<!-- ABOUTME: Codifies the existing MudBlazor wrapper system and the restrained fleet-console direction. -->

# ISLAMU Control Plane Design System

## 1. Atmosphere & Identity

The Control Plane is a quiet operational console: compact, exact, and calm under failure. Its signature is a neutral work surface with a dark mineral navigation rail and restrained green authority accents; risk and state colors carry meaning, while decoration never competes with fleet data.

## 2. Color

| Role | Token | Value | Usage |
|---|---|---|---|
| Background | `--cp-bg` | `#f4f6f5` | Main work surface |
| Surface | `--cp-panel` | `#ffffff` | Panels, forms, repeated records |
| Surface muted | `--cp-panel-muted` | `#edf1ef` | Inset status and empty states |
| Navigation | `--cp-sidebar` | `#18211d` | Primary navigation rail |
| Navigation active | `--cp-sidebar-active` | `#29372f` | Active and hovered navigation |
| Text primary | `--cp-text` | `#17211c` | Headings and body |
| Text secondary | `--cp-muted` | `#65716a` | Metadata and supporting copy |
| Border | `--cp-border` | `#d6ddd9` | Dividers and bounded controls |
| Input boundary | `--cp-input-line` | `#7a867f` | Functional input outlines and lines; at least 3:1 on white |
| Accent | `--cp-accent` | `#0d7668` | Primary commands, links, focus |
| Accent hover | `--cp-accent-hover` | `#095e54` | Hover and active command states |
| Success | `--cp-success` | `#197044` | Healthy and completed state |
| Warning | `--cp-warning` | `#8a5200` | Degraded, review, medium risk |
| Warning surface | `--cp-warning-bg` | `#fff6df` | Warning banners |
| Error | `--cp-error` | `#b42318` | Blocked, failed, destructive state |
| Scrim | `--cp-scrim` | dark navigation mixed with transparency | Reconnect and modal backdrop |

Rules:

- Accent is reserved for commands, links, selection, and focus.
- Status colors always appear with a text label or icon, never as the only signal.
- `MudTheme.PaletteLight` is the runtime palette authority. `--cp-*` and `--isl-*` aliases map to MudBlazor's emitted `--mud-palette-*` variables instead of repeating palette values in CSS.
- Functional boundaries use `--cp-input-line`; warning boundaries use the emitted warning token. Both maintain at least 3:1 contrast against their adjacent surface.
- New colors must be added here and to `MudTheme.PaletteLight` before use; feature CSS consumes emitted variables or their semantic aliases rather than raw colors.

## 3. Typography

Primary stack: `Inter, ui-sans-serif, system-ui, -apple-system, BlinkMacSystemFont, "Segoe UI", sans-serif`.

| Level | Size | Weight | Line height | Usage |
|---|---:|---:|---:|---|
| Page title | `2rem` | 700 | 1.2 | One `h1` per route |
| Section title | `1rem` | 700 | 1.3 | Compact panels and workflow sections |
| Body | `1rem` | 400 | 1.6 | Primary prose and form content |
| Body small | `0.875rem` | 400 | 1.5 | Supporting data and errors |
| Label | `0.75rem` | 700 | 1.4 | Eyebrows, status labels, metadata |

Letter spacing is always `0`. Body text never drops below `0.875rem`. Long identifiers use the same stack with `overflow-wrap: anywhere`; no separate decorative display face is used in this operational product.

## 4. Spacing & Layout

The base unit is 4px. Existing `--isl-space-1` through `--isl-space-6` map to 4, 8, 12, 16, 20, and 24px. Extended tokens are `--isl-space-8` (32px), `--isl-space-10` (40px), and `--isl-space-12` (48px).

- Maximum route content width: `72rem`.
- Desktop shell: fixed `15.5rem` navigation plus a `minmax(0, 1fr)` work area.
- Page padding: 24-32px desktop, 16-24px compact viewport.
- The shared `.cp-content` boundary declares `container-type: inline-size`; route headers and other container-aware primitives respond to available content width rather than the viewport alone.
- Repeated records use responsive grids with stable minimum tracks; forms use one column until enough width exists for two complete fields.
- The shell collapses below 780px. Fixed boards, toolbars, and action groups must declare stable tracks or minimum sizes so loading/state changes cannot shift layout.

## 5. Components

### ControlPlanePageHeader

- Structure: eyebrow, one `h1`, description, optional metadata, optional command group.
- States: default and wrapped compact layout; actions remain keyboard-reachable and move below content when constrained.
- Accessibility: the route owns one `h1`; description remains plain text; no feature instructions are embedded in the header.

### ControlPlanePanel

- Structure: semantic `section`, optional labelled header, unframed body.
- Variants: default and compact. Panels are not nested inside other panels.
- States: loading, empty, degraded, denied, conflict, and unexpected error are rendered as body states with live-region semantics.
- Surface: 1px border, 8px maximum radius, no ordinary box shadow.

### ControlPlaneActionButton

- Structure: transparent wrapper around MudBlazor `MudButton`.
- Variants: primary, outlined, warning, and destructive; icons use the enabled icon library.
- States: default, hover, active, focus-visible, disabled, and loading.
- Authority: mutation buttons render only when the matching HAL relation is present.

### Fleet Record

- Structure: unframed responsive row or one repeated bounded article containing identity, status, recent evidence, and HAL-gated commands.
- States: healthy, degraded, blocked, disabled, revoked, loading, and empty.
- Accessibility: status includes text, action names remain explicit, and row commands do not rely on position or color.

### Workflow Form

- Structure: labelled MudBlazor inputs grouped by a short semantic heading, with validation adjacent to the field and commands at the end.
- States: pristine, invalid, submitting, dependency failure, conflict, and success.
- Numeric and option inputs use select/stepper controls; binary settings use toggles; secret values are never rendered or echoed.

### ControlPlaneCommandStatus

- Structure: a stable, visually hidden live-only context followed by a visible focus-only result region with a semantic heading and bounded message.
- Loading announces a stable concise context through the live-only node and does not move focus.
- Error and success replace the visible focus-only result, use an `h2` heading, and receive programmatic focus after render.
- The focused result node never has `aria-live`, `role="status"`, or `role="alert"`; the live-only node is never focusable. The same message is therefore never both focused and announced.
- State changes replace the focus-only context in place. Pages do not retain stale command results or duplicate page-local live-region behavior.

## 6. Motion & Interaction

| Type | Duration | Easing | Usage |
|---|---:|---|---|
| Micro | 120-150ms | ease-out | Button, link, and focus response |
| Standard | 200ms | ease-in-out | Drawer, disclosure, and state replacement |

Only `transform`, `opacity`, and `filter` may animate. Motion communicates interaction or state transition; there is no ambient decoration. `prefers-reduced-motion: reduce` removes nonessential transitions. Focus restoration follows dialogs and failed/successful form submissions, and asynchronous result summaries use polite or assertive live regions as appropriate.

Command completion follows one focus contract: route navigation focuses the stable `h1`; command loading remains in context and announces once; command error or success renders an `h2` result and moves focus to its non-live summary. A node is never both a live region and a programmatic focus target.

## 7. Depth & Surface

The strategy is mixed tonal shift plus restrained borders. The page, muted inset state, white panel, and dark navigation establish depth; ordinary content uses no shadow. Modals/popovers may use MudBlazor elevation up to 2. Cards are reserved for repeated fleet records and genuinely framed tools, never page sections or nested containers.

## 8. Accessibility Constraints & Accepted Debt

Target WCAG 2.2 AA: body contrast at least 4.5:1, large text and boundaries at least 3:1, a visible focus indicator on every interactive control, complete keyboard operation, one main landmark, a skip link, correctly associated labels, and reduced-motion support. Text must wrap without overlapping controls at 375, 768, and 1280px viewports.

| Item | Location | Why accepted | Owner / Exit |
|---|---|---|---|
| Full Lighthouse and authenticated multi-breakpoint visual matrix | Blazor host | Owner-directed code-first sequencing defers broad verification | Final UI verification wave before release |
