import { definePreset } from '@primeuix/themes';
import Aura from '@primeuix/themes/aura';

const shades = [50, 100, 200, 300, 400, 500, 600, 700, 800, 900, 950] as const;
/** The --etms variables switch with the theme themselves, so both schemes share these values. */
const surfaces = {
  primary: { color: '{primary.600}', contrastColor: '#ffffff', hoverColor: '{primary.700}', activeColor: '{primary.800}' },
  text: { color: 'var(--etms-text-primary)', hoverColor: 'var(--etms-text-primary)', mutedColor: 'var(--etms-text-secondary)', hoverMutedColor: 'var(--etms-text-muted)' },
  content: {
    background: 'var(--etms-surface)', hoverBackground: 'var(--etms-surface-inset)', borderColor: 'var(--etms-border-strong)',
    color: 'var(--etms-text-primary)', hoverColor: 'var(--etms-text-primary)'
  },
  overlay: {
    select: { background: 'var(--etms-surface)', borderColor: 'var(--etms-border-strong)', color: 'var(--etms-text-primary)' },
    popover: { background: 'var(--etms-surface)', borderColor: 'var(--etms-border-strong)', color: 'var(--etms-text-primary)' }
  },
  list: {
    option: {
      focusBackground: 'var(--etms-surface-inset)', selectedBackground: 'var(--etms-tone-blue-bg)', selectedFocusBackground: 'var(--etms-tone-blue-bg)',
      color: 'var(--etms-text-primary)', focusColor: 'var(--etms-text-primary)', selectedColor: 'var(--etms-tone-blue-fg)', selectedFocusColor: 'var(--etms-tone-blue-fg)'
    }
  },
  formField: {
    background: 'var(--etms-surface)', borderColor: 'var(--etms-border-strong)', color: 'var(--etms-text-primary)',
    placeholderColor: 'var(--etms-text-secondary)', iconColor: 'var(--etms-text-secondary)', disabledBackground: 'var(--etms-surface-inset)', disabledColor: 'var(--etms-text-secondary)'
  }
};

/** PrimeNG in the colours of the application: blue actions, and the surfaces of styles/_variables.scss. */
export const etmsPreset = definePreset(Aura, {
  semantic: {
    primary: Object.fromEntries(shades.map((shade) => [shade, `{blue.${shade}}`])),
    colorScheme: { light: surfaces, dark: surfaces }
  }
});
