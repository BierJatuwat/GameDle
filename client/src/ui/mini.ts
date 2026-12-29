// The small window that stays on top: the board itself is moved there and back, so the fight goes on.

interface PictureInPicture {
  requestWindow(size: { width: number; height: number }): Promise<Window>;
}

const api = (): PictureInPicture | undefined =>
  (window as unknown as { documentPictureInPicture?: PictureInPicture }).documentPictureInPicture;

export const miniSupported = (): boolean => !!api();

/** `shape` is height over width of the board, so that the window starts out with no empty bands. */
export async function openMini(board: HTMLElement, shape: number, returned: () => void): Promise<Window> {
  const small = await api()!.requestWindow({ width: 480, height: Math.round(480 * shape) });
  const home = board.parentElement!;
  const after = board.nextSibling;
  small.document.documentElement.style.cssText = document.documentElement.style.cssText;
  for (const sheet of document.styleSheets) {
    const style = small.document.createElement('style');
    style.textContent = [...sheet.cssRules].map((rule) => rule.cssText).join('\n');
    small.document.head.appendChild(style);
  }
  small.document.body.appendChild(board);
  small.addEventListener('pagehide', () => {
    home.insertBefore(board, after);
    returned();
  });
  return small;
}
