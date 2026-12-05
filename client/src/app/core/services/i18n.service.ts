import { DOCUMENT } from '@angular/common';
import { Injectable, computed, effect, inject, signal } from '@angular/core';
import { AR_TRANSLATIONS } from '../i18n/ar';
import { EN_TRANSLATIONS, TranslationKey } from '../i18n/en';

export type AppLang = 'en' | 'ar';

@Injectable({ providedIn: 'root' })
export class I18nService {
  private readonly doc = inject(DOCUMENT);
  private readonly storageKey = 'commercecore_lang';

  readonly lang = signal<AppLang>(this.resolveInitialLang());
  readonly isRtl = computed(() => this.lang() === 'ar');

  constructor() {
    this.applyDirectionToDom(this.lang());

    effect(() => {
      const current = this.lang();
      this.applyDirectionToDom(current);
      try {
        localStorage.setItem(this.storageKey, current);
      } catch {
        // Ignore storage errors in restricted contexts
      }
    });
  }

  toggleLang(): void {
    this.lang.update((current) => (current === 'en' ? 'ar' : 'en'));
  }

  setLang(lang: AppLang): void {
    this.lang.set(lang);
  }

  t(key: string, params?: Record<string, string | number>): string {
    const dictionary = this.lang() === 'ar' ? AR_TRANSLATIONS : EN_TRANSLATIONS;
    const raw = (dictionary as Record<string, string>)[key as TranslationKey]
      ?? (EN_TRANSLATIONS as Record<string, string>)[key]
      ?? key;

    if (!params) {
      return raw;
    }

    return Object.entries(params).reduce(
      (acc, [paramKey, value]) => acc.replaceAll(`{${paramKey}}`, String(value)),
      raw
    );
  }

  private resolveInitialLang(): AppLang {
    try {
      const saved = localStorage.getItem(this.storageKey);
      if (saved === 'ar' || saved === 'en') {
        return saved;
      }
    } catch {
      // Fallback to default
    }
    return 'en';
  }

  private applyDirectionToDom(lang: AppLang): void {
    const root = this.doc.documentElement;
    root.lang = lang;
    root.dir = lang === 'ar' ? 'rtl' : 'ltr';
  }
}
