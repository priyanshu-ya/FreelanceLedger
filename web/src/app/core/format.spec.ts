import { formatRupees, todayInIndia, whatsAppLink } from './format';

describe('formatting', () => {
  it('groups rupees the Indian way', () => expect(formatRupees(1234567.5)).toBe('₹12,34,567.50'));

  it('gives a calendar date', () => expect(todayInIndia()).toMatch(/^\d{4}-\d{2}-\d{2}$/));

  it('treats ten digit numbers as Indian', () => {
    expect(whatsAppLink('098765 43210', 'Hi')).toBe('https://wa.me/919876543210?text=Hi');
    expect(whatsAppLink('+44 7911 123456', 'Hi')).toBe('https://wa.me/447911123456?text=Hi');
    expect(whatsAppLink(null, 'a b')).toBe('https://wa.me/?text=a%20b');
  });
});
