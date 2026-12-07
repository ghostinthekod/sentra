// Writes TypeScript types for the two APIs from their checked-in OpenAPI descriptions.
// The description is read here and handed over as an object: the generator's own file loading
// takes a "#" in a folder name for the start of a URL fragment.
import { mkdir, readFile, writeFile } from 'node:fs/promises';
import openapiTS, { astToString } from 'openapi-typescript';

const web = new URL('../', import.meta.url);

for (const api of ['analyst', 'ingestion']) {
  const description = JSON.parse(await readFile(new URL(`openapi/${api}.json`, web), 'utf8'));
  const types = astToString(await openapiTS(description));
  await mkdir(new URL('src/api/generated/', web), { recursive: true });
  await writeFile(new URL(`src/api/generated/${api}.d.ts`, web), types);
}
