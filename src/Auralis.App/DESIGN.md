# Auralis desktop mixer

## Signal flow

The mixer keeps inputs on the left and output buses on the right. The selected channel's controls occupy the space above the outputs. Select a strip to edit its name, endpoint, stereo processing or effects. The format button opens the matching device editor. Output selection adds bus type and exclusive mode where supported. Width and delay controls refer to stereo width and milliseconds respectively.

Each input has one send key per output. Click to connect, right-click to adjust that send's gain. Hover or focus previews both ends of a send. Selecting an output highlights all inputs feeding it. Selecting an input shows its destinations. Channel names can change without changing a route.

Each strip owns one vertical gain fader and one stereo peak meter. A short click on the track sets gain, dragging the cap preserves the initial pointer offset, Shift gives fine control and Home or a double-click restores unity. Peak hold and clipping colors come from engine readings. Silence leaves the segments unlit.

## Layout and rendering

The navigation rail contains mixing, effects, applications, media, ASIO and devices. The former control, routing, channel, scene and network pages have no navigation, menu or background service in this desktop shell. Existing profile fields remain readable.

The preferred size is 1360 × 836 WPF units, capped to the Windows work area. Each bank uses at most five columns and wraps independently. Narrow strips place sends under their faders. Small work areas can scroll the shared surface. Selecting a channel preserves window size. Input accents use mint, hardware buses amber and virtual buses violet. A light center line marks the gain setting on each ridged fader cap.

The scale drawing is cached per control size and monitor DPI. The meter uses a shared LED pattern and redraws on changes. Button releases and workspace transitions use finite animations and respect the Windows client animation setting. Hidden workspaces stop their UI polling. When minimized or in the tray the window skips meter presentation and limits routine running-state notifications to one per second. Stream stops still trigger the system playback safety check.

## Login

The installer uses the console's `--startup-task` entry when registering a per-user administrator task. The entry checks the fixed current-user marker, invokes the existing Task Scheduler task through COM and exits without creating a window. The task and ordinary direct startup both run `--startup`. Legacy registration commands remain recognizable. An absent Run value on a previously registered task stays disabled during updates.

Login initializes the hidden shell handle, tray icon and audio session. The first explicit tray open builds the mixer and shows the window. Hover leaves the window hidden. A manual launch displays the console immediately.

## Verification

Run the application with `--smoke-test --smoke-inputs 10 --smoke-outputs 10 --smoke-mixed-buses --smoke-layout --smoke-workspaces --snapshot artifacts/mixer.png` for a WPF render without opening audio endpoints. Add `--snapshot-bank outputs` to select the first output on the same surface. The layout check covers balanced and asymmetric channel counts, 820 × 640 through 1450 × 910, control bindings, legacy addresses and send identity.

## Bus identity

Output addresses are persistent metadata separate from output IDs and user names. A identifies a hardware output and B a virtual or software bus. A send follows `input → output ID → bus.DeviceId`. The selected output's A 硬件 / B 虚拟 selector allocates the first free number in the new group and clears the previous device binding. Existing peer addresses and route IDs are preserved. B buses disable WASAPI exclusive access. Automatic B endpoints resolve the corresponding virtual recording number.

Legacy addresses are normalized together before assignment. Explicit addresses and unknown or disconnected devices are preserved. The toolbar reports samples per channel and estimated duration for one engine buffer. Hardware and ASIO buffers may add latency.
