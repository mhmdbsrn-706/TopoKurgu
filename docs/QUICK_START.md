# TopoKurgu 1.5.1 • Quick start

Run TopoKurgu.exe from the extracted Windows x64 folder or open TopoKurgu from the Start menu after installation. The desktop runtime is included. Local SQL Express is optional.

## Appearance and navigation

Choose **View → Language → English** or **Görünüm → Dil → English**. Toggle **Dark theme** with Ctrl+Shift+D. These preferences apply to open windows and are saved in your Windows profile. Project data, device names, IOS commands and user notes stay unchanged. F8 results, report history and PDF and CSV exports follow the selected language. Some simulation messages remain in Turkish.

## Run a lab

1. Press Ctrl+K in Start Center and type LAB-07. Press Enter when a single template matches. Esc clears your search.
2. Press F6 to focus the logical canvas. Use the arrow keys to select a device and Enter to configure it. Ctrl+G groups devices. Move a selection with Shift and an arrow key. Undo with Ctrl+Z.
3. On R1 and R2 open Config → OSPF. Set process 1. Enter `172.16.0.0 0.0.0.3 area 0` on both routers. Add `10.10.1.0 0.0.0.255 area 0` on R1 and `10.10.2.0 0.0.0.255 area 0` on R2. Apply and save to NVRAM on each device.
4. Run `show ip route` and `show ip ospf neighbor` in the CLI. Press F8 for grades, diagnostics and the reachability matrix. Select Add to history and press Ctrl+S to keep the report.
5. Open Instructor → Assignment and rules to build a 100-point exercise or save an independent student copy. Existing device and service configuration remains in this copy.

## Explore a topology

Ctrl+1 opens the logical canvas and Ctrl+2 opens the physical rack. Ctrl+0 fits the canvas. Choose Simulation and send a simple PDU. Click Capture / Next to advance. Double-click an event to examine its OSI layers. Scroll the panel if its event list is below the visible area.

In LAB-03, R1 → Config → Access lists creates IPv4 rules. The first matching rule wins. Enable a test account on R1 → Config → Remote terminal, then connect to 192.168.10.1 from SRV-CORE → Desktop → Terminal → Remote terminal. Connections stay inside the project. Use test credentials only.

## Protect your work

Save a .nsim file with Ctrl+S. Autosave checks for edits every 15 seconds. After an interruption choose File → Recover project. File → Previous versions opens a separate copy. Save it with the name you want. SQL Express library versions are independent of the current file.

The full Turkish guide is included as KULLANIM_KILAVUZU.md.
