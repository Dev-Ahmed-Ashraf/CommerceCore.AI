import { DOCUMENT } from '@angular/common';
import { Injectable, effect, inject, signal } from '@angular/core';

export type ThemeMode = 'dark' | 'light';

@Injectable({ providedIn: 'root' })
export class ThemeService {
  private readonly doc = inject(DOCUMENT);
  private readonly storageKey = 'commercecore_theme';

  readonly theme = signal<ThemeMode>(this.resolveInitialTheme());

  constructor() {
    this.applyThemeToDom(this.theme());

    effect(() => {
      const current = this.theme();
      this.applyThemeToDom(current);
      try {
        localStorage.setItem(this.storageKey, current);
      } catch {
        // Ignore storage errors in restricted contexts
      }
    });
  }

  toggleTheme(): void {
    this.theme.update((current) => (current === 'dark' ? 'light' : 'dark'));
  }

  setTheme(mode: ThemeMode): void {
    this.theme.set(mode);
  }

  private resolveInitialTheme(): ThemeMode {
    try {
      const saved = localStorage.getItem(this.storageKey);
      if (saved === 'light' || saved === 'dark') {
        return saved;
      }
    } catch {
      // Fallback to default
    }
    return 'dark';
  }

  private applyThemeToDom(mode: ThemeMode): void {
    const root = this.doc.documentElement;
    root.setAttribute('data-theme', mode);
    root.classList.toggle('dark', mode === 'dark');
  }
}
