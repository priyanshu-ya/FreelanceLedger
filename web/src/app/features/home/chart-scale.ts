/** The top of the axis: the next 1, 2, 4, 5 or 10 times a power of ten, so the halfway line is a round number. */
export function axisTop(largest: number): number {
  if (largest <= 0) return 1000;
  const power = 10 ** Math.floor(Math.log10(largest));
  return [1, 2, 4, 5, 10].map((step) => step * power).find((top) => top >= largest)!;
}

/** Short rupee labels with Indian units: ₹800, ₹45k, ₹1.5L, ₹2Cr. */
export function shortRupees(amount: number): string {
  const units: [number, string][] = [[1e7, 'Cr'], [1e5, 'L'], [1e3, 'k']];
  const [size, suffix] = units.find(([size]) => amount >= size) ?? [1, ''];
  return '₹' + Number((amount / size).toFixed(size === 1 ? 0 : 1)) + suffix;
}
