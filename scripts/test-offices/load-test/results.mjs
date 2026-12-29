// קורא את קובצי התוצאות של המשרדים, לפי סדר המשרדים
import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';

export const readResults = folder => readdirSync(folder)
  .filter(name => /^result-test-office-\d+\.json$/.test(name))
  .map(name => JSON.parse(readFileSync(join(folder, name), 'utf8')))
  .sort((a, b) => a.office.localeCompare(b.office));
