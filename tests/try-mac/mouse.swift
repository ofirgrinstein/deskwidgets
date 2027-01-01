// Moves a real pointer: mouse click x y | mouse drag x y to-x to-y | mouse key code [command]
import CoreGraphics
import Foundation
let a = CommandLine.arguments, n = a.dropFirst(2).compactMap { Double($0) }
func send(_ type: CGEventType, _ x: Double, _ y: Double) {
    CGEvent(mouseEventSource: nil, mouseType: type, mouseCursorPosition: CGPoint(x: x, y: y), mouseButton: .left)?.post(tap: .cghidEventTap)
    usleep(60_000)
}
if a[1] == "key" {
    for down in [true, false] {
        let e = CGEvent(keyboardEventSource: nil, virtualKey: CGKeyCode(n[0]), keyDown: down)
        e?.flags = a.last == "command" ? .maskCommand : [] // Or one would stay held for the next.
        e?.post(tap: .cghidEventTap); usleep(60_000)
    }
    exit(0)
}
send(.mouseMoved, n[0], n[1])
send(.leftMouseDown, n[0], n[1])
if a[1] == "drag" {
    for i in 1...15 { let t = Double(i) / 15; send(.leftMouseDragged, n[0] + (n[2] - n[0]) * t, n[1] + (n[3] - n[1]) * t) }
    send(.leftMouseUp, n[2], n[3])
} else { send(.leftMouseUp, n[0], n[1]) }
