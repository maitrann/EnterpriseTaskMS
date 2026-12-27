/** Same name, same colour, everywhere and for everyone, with nothing to configure. */
export function labelClass(name: string): string {
  let hash = 0;
  for (const char of name.trim().toLocaleLowerCase('vi')) hash = (hash * 31 + char.codePointAt(0)!) % 100_003;
  return `label-${hash % 6}`;
}