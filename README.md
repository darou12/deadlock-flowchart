# Deadlock Flowchart

A Windows app for building Deadlock pick / ban flowcharts like the orange bubble charts.

## Open the app

Double-click `Deadlock Flowchart.bat`, or run:

```powershell
dotnet run --project DeadlockFlowchart.csproj
```

A published copy is also placed at `publish\DeadlockFlowchart.exe`.

## How to use

1. Click **Shapes** on the right, then click a shape or folder to add it to the canvas. You can also drag a shape or folder onto the board.
2. Click **Colors** under Shapes. Click a tiny color circle to paint the selected bubbles, or drag a circle onto a bubble. The last checkered circle opens more color options.
3. Click the text in a bubble to rename it.
4. Drag any hero from the right-hand list into a bubble, or select a bubble and click a hero.
5. Right-click a bubble for a context menu. Right-click a hero portrait to remove that hero.
6. Drag a blue handle out from a selected bubble and release on empty canvas to pick a shape to add and connect.
7. Click **Add folder**, drag bubbles onto the folder, then double-click the folder to open it. Other bubbles hide until you click **Back**.
8. Click and drag on empty canvas to draw a selection box around multiple bubbles.
9. With several bubbles selected, drag any one of them to move the group, click **Edit text** or press F2 to rename them together, or press Delete.
10. Ctrl+click adds or removes a bubble from the selection. Ctrl+A selects every bubble.
11. Select a bubble and drag a blue handle to another bubble to connect them, or use **Connect**.
12. Use **Save**, **Load**, and **Export PNG** from the top bar.

Ctrl+Z undoes the last change. Ctrl+C copies the selected bubbles, and Ctrl+V pastes them. Ctrl + mouse wheel zooms. Middle-mouse drag pans the canvas. The scene grows when you drag bubbles toward an edge, including left and above the original chart.

## Download

Friends can download the Windows app from the latest GitHub release:

https://github.com/darou12/deadlock-flowchart/releases/latest

Download `DeadlockFlowchart.zip` and unzip it. A folder named `Deadlock Flowchart` appears with the app inside. Open that folder and double-click `DeadlockFlowchart.exe`. No GitHub account or extra install is required.

## Share with friends

Give them `DeadlockFlowchart.zip`. They unzip it, open the `Deadlock Flowchart` folder, and double-click `DeadlockFlowchart.exe`. No GitHub account or extra install is required.
