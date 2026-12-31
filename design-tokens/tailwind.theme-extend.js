/**
 * LCMusicplayer 1.1.0 — Tailwind theme.extend（配合 design-tokens/themes.css 使用）
 * 语义变量驱动，不写死十六进制；在根节点加 data-theme="<id>" 即可整体换肤。
 */
module.exports = {
  theme: {
    extend: {
      colors: {
        background: 'var(--background)',
        foreground: 'var(--foreground)',
        card: {
          DEFAULT: 'var(--card)',
          foreground: 'var(--card-foreground)',
        },
        popover: 'var(--popover)',
        primary: {
          DEFAULT: 'var(--primary)',
          foreground: 'var(--primary-foreground)',
          50: 'var(--primary-50)',
          100: 'var(--primary-100)',
          200: 'var(--primary-200)',
          300: 'var(--primary-300)',
          400: 'var(--primary-400)',
          500: 'var(--primary-500)',
          600: 'var(--primary-600)',
          700: 'var(--primary-700)',
          800: 'var(--primary-800)',
          900: 'var(--primary-900)',
          950: 'var(--primary-950)',
        },
        secondary: 'var(--secondary)',
        muted: {
          DEFAULT: 'var(--muted)',
          foreground: 'var(--muted-foreground)',
        },
        accent: {
          DEFAULT: 'var(--accent)',
          foreground: 'var(--accent-foreground)',
        },
        border: 'var(--border)',
        ring: 'var(--ring)',
        selected: 'var(--selected)',
        success: 'var(--success)',
        warning: 'var(--warning)',
        info: 'var(--info)',
        destructive: 'var(--destructive)',
      },
      borderRadius: {
        dock: 'var(--radius)',
      },
    },
  },
};
