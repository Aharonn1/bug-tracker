import { lazy, type ComponentType } from 'react';

const RETRY_DELAYS_MS = [1000, 3000];

// הקוד של העמוד לא הגיע גם אחרי ניסיונות חוזרים. לא באג: הרשת נפלה, או
// שהגרסה של הטאב כבר לא קיימת בשרת
export class PageLoadError extends Error {}

function whenOnline(): Promise<void> {
  if (navigator.onLine) return Promise.resolve();
  return new Promise((resolve) => window.addEventListener('online', () => resolve(), { once: true }));
}

const wait = (ms: number) => new Promise((resolve) => setTimeout(resolve, ms));

export async function loadWithRetry<T>(load: () => Promise<T>): Promise<T> {
  for (let attempt = 0; ; attempt++) {
    await whenOnline();
    try {
      return await load();
    } catch (err) {
      // נפילת רשת באמצע ההורדה לא נספרת כניסיון - ממתינים שהחיבור יחזור
      if (!navigator.onLine) {
        attempt--;
        continue;
      }
      if (attempt >= RETRY_DELAYS_MS.length) {
        throw new PageLoadError(err instanceof Error ? err.message : String(err));
      }
      await wait(RETRY_DELAYS_MS[attempt]);
    }
  }
}

// React.lazy זוכר כישלון לתמיד, אז הניסיונות החוזרים חייבים לקרות לפניו
export function lazyPage<T extends ComponentType<any>>(load: () => Promise<{ default: T }>) {
  return lazy(() => loadWithRetry(load));
}
