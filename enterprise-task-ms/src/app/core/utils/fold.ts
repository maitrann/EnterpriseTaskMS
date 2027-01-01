/** Lower case without Vietnamese marks, as the server's TextFold does it. */
export const fold = (text: string) => text.toLowerCase().normalize('NFD').replace(/[\u0300-\u036f]/g, '').replace(/đ/g, 'd');
export const hasMarks = (text: string) => fold(text) !== text.toLowerCase();
