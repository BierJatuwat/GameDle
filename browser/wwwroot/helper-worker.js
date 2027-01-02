// One worker of a helping browser (task 52): one runtime, no shared memory. It is given the data of the run, then
// one measurement at a time, and answers each with what it came to.
import { dotnet } from './_framework/dotnet.js';

let measuring;

onmessage = async ({ data }) => {
  try {
    if (data.files !== undefined) {
      const runtime = await dotnet.create();
      measuring = (await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName)).Measuring;
      postMessage({ ready: { content: measuring.Help(data.files) } });
    } else {
      const { build, preset } = data.job;
      const { seed, fights, quick, maxStage } = data.rules;
      const [stage, clear] = measuring.Job(build, preset, String(seed), fights, quick, maxStage).split(' ');
      postMessage({ index: data.index, value: { stage: Number(stage), clearMs: clear ? Number(clear) : null } });
    }
  } catch (error) {
    postMessage({ error: String(error?.stack ?? error) });
  }
};
