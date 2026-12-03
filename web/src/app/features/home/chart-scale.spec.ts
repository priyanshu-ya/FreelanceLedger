import { axisTop, shortRupees } from './chart-scale';

describe('chart scale', () => {
  it('rounds the axis up to a readable figure', () => {
    expect([0, 700, 1000, 1001, 41_000, 250_000].map(axisTop)).toEqual([1000, 1000, 1000, 2000, 50_000, 400_000]);
  });

  it('labels rupees in thousands, lakhs and crores', () => {
    expect([0, 800, 45_000, 150_000, 20_000_000].map(shortRupees)).toEqual(['₹0', '₹800', '₹45k', '₹1.5L', '₹2Cr']);
  });
});
