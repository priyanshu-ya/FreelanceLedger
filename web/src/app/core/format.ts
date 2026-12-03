import { Pipe, PipeTransform } from '@angular/core';

const rupees = new Intl.NumberFormat('en-IN', { style: 'currency', currency: 'INR' });
/** Business dates carry no time zone, so they are formatted as written. */
const day = new Intl.DateTimeFormat('en-IN', { day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC' });
/** Timestamps are stored in UTC and shown in India time. */
const moment = new Intl.DateTimeFormat('en-IN', { dateStyle: 'medium', timeStyle: 'short', timeZone: 'Asia/Kolkata' });

export const formatRupees = (amount: number) => rupees.format(amount);

/** Today's calendar date in India as yyyy-mm-dd, optionally shifted. */
export function todayInIndia(addDays = 0): string {
  const instant = new Date(Date.now() + addDays * 86_400_000);
  return new Intl.DateTimeFormat('en-CA', { timeZone: 'Asia/Kolkata' }).format(instant);
}

/** True when the app is opened as localhost: links it makes then work on no other device. */
export const linksStayOnThisComputer = (host = location.hostname) => ['localhost', '127.0.0.1', '[::1]'].includes(host);

/** A wa.me link; 10-digit numbers are taken to be Indian. */
export function whatsAppLink(phone: string | null | undefined, text: string): string {
  let digits = (phone ?? '').replace(/\D/g, '').replace(/^0/, '');
  if (digits.length === 10) digits = '91' + digits;
  return `https://wa.me/${digits}?text=${encodeURIComponent(text)}`;
}

/** A random UUID, also where crypto.randomUUID is missing (plain-http addresses). */
export function newId(): string {
  if (typeof crypto.randomUUID === 'function') return crypto.randomUUID();
  const b = crypto.getRandomValues(new Uint8Array(16));
  b[6] = (b[6] & 0x0f) | 0x40;
  b[8] = (b[8] & 0x3f) | 0x80;
  const h = [...b].map((x) => x.toString(16).padStart(2, '0')).join('');
  return `${h.slice(0, 8)}-${h.slice(8, 12)}-${h.slice(12, 16)}-${h.slice(16, 20)}-${h.slice(20)}`;
}

/** Camera photos are often too large to upload; this scales them down and drops their metadata. */
export async function shrinkPhoto(file: File, longestSide = 2000): Promise<Blob> {
  const image = await createImageBitmap(file);
  const scale = Math.min(1, longestSide / Math.max(image.width, image.height));
  const canvas = Object.assign(document.createElement('canvas'), {
    width: Math.round(image.width * scale), height: Math.round(image.height * scale),
  });
  canvas.getContext('2d')!.drawImage(image, 0, 0, canvas.width, canvas.height);
  image.close();
  return new Promise((resolve, reject) =>
    canvas.toBlob((blob) => (blob ? resolve(blob) : reject(new Error('Could not read the photo.'))), 'image/jpeg', 0.85));
}

export function saveFile(blob: Blob, name: string) {
  const url = URL.createObjectURL(blob);
  const link = Object.assign(document.createElement('a'), { href: url, download: name });
  link.click();
  setTimeout(() => URL.revokeObjectURL(url), 10_000);
}

@Pipe({ name: 'inr' })
export class InrPipe implements PipeTransform {
  transform(amount: number) { return rupees.format(amount); }
}

@Pipe({ name: 'day' })
export class DayPipe implements PipeTransform {
  transform(date: string) { return day.format(new Date(date + 'T00:00:00Z')); }
}

@Pipe({ name: 'ist' })
export class IstPipe implements PipeTransform {
  transform(instant: string) { return moment.format(new Date(instant)); }
}
