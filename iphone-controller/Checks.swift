import Foundation
import CoreGraphics

@main
struct Checks {
    static func main() {
        let movement = PadMotion.points(CGPoint(x: 0.5, y: -150.0 / 310))
        precondition(movement?.x == 120 && movement?.y == -60)
        precondition(PadMotion.points(.zero) == nil)
        precondition(PadMotion.points(CGPoint(x: CGFloat.nan, y: 1)) == nil)
        precondition(PadMotion.points(CGPoint(x: 1, y: CGFloat.infinity)) == nil)
        print("PASS  PadMotion")

        var tap = FinderTouchBoundary()
        precondition(!tap.ready)
        tap.receive(1, drained: true, uptime: 1)
        tap.scrolled(1)
        tap.receive(1, drained: true, uptime: 1.1)
        tap.receive(2, drained: true, uptime: 2)
        tap.receive(2, drained: true, uptime: 2.1)
        tap.receive(3, drained: false, uptime: 2.2)
        precondition(!tap.consume(2.25, uptime: 2.3))
        tap.receive(4, drained: true, uptime: 3)
        precondition(!tap.consume(2.99, uptime: 3.01))
        precondition(tap.consume(3.05, uptime: 3.12))
        precondition(!tap.consume(3.05, uptime: 3.13))
        tap.receive(0, drained: true, uptime: 4)
        precondition(!tap.ready)
        tap.receive(6, drained: true, uptime: 5)
        precondition(!tap.consume(3.9, uptime: 5.1))
        precondition(tap.consume(5.05, uptime: 5.1))
        print("PASS  FinderTouchBoundary")
    }
}
