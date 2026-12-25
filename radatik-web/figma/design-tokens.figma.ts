/**
 * RadaTik SPA design tokens — BrandKit RADATIK Identity.
 *
 * Sync these with Figma local variables (Light + Dark modes):
 *
 * | Token              | Light     | Dark      |
 * |--------------------|-----------|-----------|
 * | rt-primary         | #0F766E   | #2DD4BF   |
 * | rt-secondary       | #D7832E   | #FFB03A   |
 * | rt-page            | #F4F7FB   | #061018   |
 * | rt-surface         | #ffffff   | #0C1622   |
 * | rt-elevated        | #ffffff   | #132032   |
 * | rt-neutral-text    | #10141C   | #F4F8FF   |
 * | rt-neutral-mid     | #8E8E8E   | #C5D0DC   |
 * | rt-border          | #D1FAE5   | slate/14% |
 * | rt-green           | #059669   | #34d399   |
 * | rt-danger          | #dc2626   | #f87171   |
 *
 * Typography: Poppins (EN), Cairo (AR)
 * Radius: buttons xl (12px), cards 2xl (16px), inputs xl (12px)
 * Breakpoints: mobile <768, tablet md 768+, laptop lg 1024+, xl 1280+
 */
export const designTokens = {
  light: {
    primary: '#0F766E',
    secondary: '#D7832E',
    page: '#F4F7FB',
    surface: '#ffffff',
    ink: '#10141C',
  },
  dark: {
    primary: '#2DD4BF',
    secondary: '#FFB03A',
    page: '#061018',
    surface: '#0C1622',
    ink: '#F4F8FF',
  },
} as const
