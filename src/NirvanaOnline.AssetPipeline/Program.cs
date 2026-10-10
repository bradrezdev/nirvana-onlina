// NirvanaOnline.AssetPipeline — Tantra asset reverse-engineering CLI.
//
// Hand-rolled argv parsing lives in Cli/CommandDispatcher. This file is just
// the entry point: it forwards argv and uses the returned exit code.

using NirvanaOnline.AssetPipeline.Cli;

return CommandDispatcher.Dispatch(args);
