// The small window that stays on top: the board itself is moved there and back, so the fight goes on.

interface PictureInPicture {
  requestWindow(size: { width: number; height: number }): Promise<Window>;
}

const api = (): PictureInPicture | undefined =>
  (window as unknown as { documentPictureInPicture?: PictureInPicture }).documentPictureInPicture;

/** `shape` is height over width of the board, so that the window starts out with no empty bands. */
export async function openMini(board: HTMLElement, shape: number, returned: () => void): Promise<Window> {
  const small = await api()!.requestWindow({ width: 480, height: Math.round(480 * shape) });
  const home = board.parentElement!;
  const after = board.nextSibling;
  // The board brings its own style along; the window has only to give it all of its room.
  small.document.documentElement.style.height = '100%';
  small.document.body.style.cssText = 'margin: 0; height: 100%; overflow: hidden';
  small.document.body.appendChild(board);
  small.addEventListener('pagehide', () => {
    home.insertBefore(board, after);
    returned();
  });
  return small;
}
