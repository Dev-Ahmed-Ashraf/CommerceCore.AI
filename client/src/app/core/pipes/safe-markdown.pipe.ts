import { Pipe, PipeTransform, inject } from '@angular/core';
import { DomSanitizer, SafeHtml } from '@angular/platform-browser';

@Pipe({
  name: 'safeMarkdown',
  standalone: true
})
export class SafeMarkdownPipe implements PipeTransform {
  private readonly sanitizer = inject(DomSanitizer);

  transform(value: string | null | undefined): SafeHtml {
    if (!value) {
      return '';
    }

    const escaped = value
      .replace(/&/g, '&amp;')
      .replace(/</g, '&lt;')
      .replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;')
      .replace(/'/g, '&#39;');

    const lines = escaped.split(/\r?\n/);
    const htmlParts: string[] = [];
    let listType: 'ul' | 'ol' | null = null;

    const closeList = () => {
      if (listType) {
        htmlParts.push(`</${listType}>`);
        listType = null;
      }
    };

    const formatInline = (text: string): string =>
      text
        .replace(/`([^`]+)`/g, '<code class="px-1 py-0.5 rounded cc-badge-neutral cc-num text-[11px]" dir="ltr">$1</code>')
        .replace(/\*\*([^*]+)\*\*/g, '<strong class="font-semibold cc-text-primary">$1</strong>');

    for (const rawLine of lines) {
      const line = rawLine.trim();

      if (!line) {
        closeList();
        continue;
      }

      const headingMatch = line.match(/^(#{1,3})\s+(.+)$/);
      if (headingMatch) {
        closeList();
        const level = headingMatch[1].length;
        const sizeClass = level === 1 ? 'text-base' : level === 2 ? 'text-sm' : 'text-xs uppercase tracking-wider cc-text-secondary';
        htmlParts.push(`<div class="font-semibold cc-text-primary ${sizeClass} pt-1">${formatInline(headingMatch[2])}</div>`);
        continue;
      }

      const bulletMatch = line.match(/^[-*•]\s+(.+)$/);
      if (bulletMatch) {
        if (listType !== 'ul') {
          closeList();
          listType = 'ul';
          htmlParts.push('<ul class="list-disc ps-5 space-y-1">');
        }
        htmlParts.push(`<li>${formatInline(bulletMatch[1])}</li>`);
        continue;
      }

      const orderedMatch = line.match(/^\d+\.\s+(.+)$/);
      if (orderedMatch) {
        if (listType !== 'ol') {
          closeList();
          listType = 'ol';
          htmlParts.push('<ol class="list-decimal ps-5 space-y-1">');
        }
        htmlParts.push(`<li>${formatInline(orderedMatch[1])}</li>`);
        continue;
      }

      closeList();
      htmlParts.push(`<p>${formatInline(line)}</p>`);
    }

    closeList();
    return this.sanitizer.bypassSecurityTrustHtml(htmlParts.join(''));
  }
}
