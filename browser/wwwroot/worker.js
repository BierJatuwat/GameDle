// One worker, one runtime, no shared memory. It measures what it is given, one at a time, and answers each.
import { dotnet } from './_framework/dotnet.js';

let exports;
let memory;

onmessage = async ({ data }) => {
  try {
    if (data.files !== undefined) {
      const runtime = await dotnet.create();
      memory = () => runtime.Module.HEAP8.buffer.byteLength;
      exports = (await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName)).Measuring;
      postMessage({ ready: exports.Load(data.files, data.seed) });
    } else {
      const line = exports.Measure(data.build, data.preset);
      postMessage({ index: data.index, line, memory: memory() });
    }
  } catch (error) {
    postMessage({ error: String(error?.stack ?? error) });
  }
};
