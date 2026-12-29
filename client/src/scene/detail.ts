// How much is written and shown goes by the size of the picture, wherever it is: the small window, or the
// page itself on a narrow screen.

export const isCompact = (width: number, height: number): boolean => width < 720 || height < 440;
