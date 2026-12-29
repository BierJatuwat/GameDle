// The 3D board on the replay page: fetched only when it is wanted, and never in the way when it cannot be
// had. While it is not ready the page draws in 2D.

const TROUBLE = {
  unbuilt: 'ยังไม่ได้ build ส่วน 3D จึงแสดง 2D แทน ให้รันในโฟลเดอร์ client/: npm ci แล้ว npm run build',
  webgl: 'เบราว์เซอร์นี้เปิด WebGL ไม่ได้ จึงแสดง 2D แทน',
  lost: 'ภาพ 3D หลุดกลางคัน จึงแสดง 2D แทน กด 3D เพื่อลองใหม่',
  fight: 'ไฟต์นี้เก็บไว้ก่อนมี 3D ไม่มีข้อมูลสำหรับวาด จึงแสดง 2D แทน',
  model: 'โหลดโมเดล 3D ไม่สำเร็จ จึงแสดง 2D แทน กด 3D เพื่อลองใหม่',
  data: 'โหลดส่วน 3D ไม่สำเร็จ จึงแสดง 2D แทน กด 3D เพื่อลองใหม่',
  draw: 'วาด 3D ไม่สำเร็จ จึงแสดง 2D แทน กด 3D เพื่อลองใหม่',
};

const trouble = (kind, cause) => Object.assign(new Error(kind), { trouble: kind, cause });

export class View3d {
  /** off, loading, ready or failed. */
  status = 'off';
  /** Why it failed, in words for the player. */
  note = '';
  board = null;
  #box;
  #changed;
  #turn = 0;
  #opening = null;
  #held = null;
  #tries = 0;

  constructor(box, changed) {
    this.#box = box;
    this.#changed = changed;
  }

  /** Fetches the board ahead of the first fight. */
  async warm() {
    const turn = ++this.#turn;
    this.#set('off');
    try {
      await this.#open();
      if (turn === this.#turn) this.#changed();
    } catch (error) {
      if (turn === this.#turn) this.#fail(error);
    }
  }

  /** Puts a fight on the board; of several asked for in a row only the last one shows. */
  async bring(fight, skillNames) {
    const turn = ++this.#turn;
    if (this.board && this.#held === fight) return this.#set('ready');
    this.#set('loading');
    try {
      const board = await this.#open();
      if (turn !== this.#turn) return;
      this.#held = null;
      if (!(await board.show(fight, skillNames))) return;
      this.#held = fight;
      if (turn === this.#turn) this.#set('ready');
    } catch (error) {
      if (turn === this.#turn) this.#fail(error);
    }
  }

  /** Back to 2D. The board is kept, undrawn, so that coming back to it is at once. */
  leave() {
    this.#turn++;
    this.board?.closeSmall();
    this.#set('off');
  }

  draw(t) {
    try {
      this.board.draw(t);
    } catch (error) {
      this.#drop(trouble('draw', error));
    }
  }

  #set(status, note = '') {
    this.status = status;
    this.note = note;
    this.#changed();
  }

  #fail(error) {
    console.warn('3D:', error.trouble ?? 'draw', error.cause ?? error.message);
    this.board?.closeSmall();
    this.#set('failed', TROUBLE[error.trouble] ?? TROUBLE.draw);
  }

  // The board is of no more use: the next time it is wanted a new one is made.
  #drop(error) {
    this.#turn++;
    const { board } = this;
    this.board = null;
    this.#opening = null;
    this.#held = null;
    // Closed first, so that the page has its board back in place before it goes.
    board?.closeSmall();
    board?.dispose();
    this.#fail(error);
  }

  #open() {
    this.#opening ??= this.#make().catch((error) => {
      this.#opening = null;
      throw error;
    });
    return this.#opening;
  }

  async #make() {
    // A file that could not be had is remembered as such by the browser, so each try has its own address.
    const file = new URL(`play/board.js${this.#tries ? `?try=${this.#tries}` : ''}`, document.baseURI).href;
    let module;
    try {
      module = await import(file);
    } catch (error) {
      this.#tries++;
      const answer = await fetch(file, { cache: 'no-store' }).catch(() => null);
      throw trouble(answer?.status === 404 ? 'unbuilt' : 'data', error);
    }
    const board = await module.createBoard(this.#box, {
      lost: () => {
        if (this.board === board) this.#drop(trouble('lost'));
      },
    });
    this.board = board;
    return board;
  }
}
