import SwiftUI
import UIKit

enum PadTouch { case tap, secondary, move(CGPoint), scroll(CGPoint), hold, drag(CGPoint), release, cancel
    #if SD_PERSONAL_MOUSE && !SD_POINTER_WINDOW
    case scrollBoundary
    #endif
}

struct TouchSurface: UIViewRepresentable {
    var boardUnits=false
    var receive: (PadTouch) -> Void
    func makeUIView(context: Context) -> Surface { Surface() }
    func updateUIView(_ view: Surface, context: Context) { view.boardUnits=boardUnits; view.receive = receive }

    final class Surface: UIView, UIGestureRecognizerDelegate {
        func gestureRecognizer(_ a:UIGestureRecognizer,shouldRecognizeSimultaneouslyWith b:UIGestureRecognizer)->Bool {
            #if SD_ORDINARY_DRAG
            return false
            #else
            return a is UILongPressGestureRecognizer && b is UIPanGestureRecognizer
            #endif
        }
        #if SD_MENU_MOUSE && os(iOS)
        // .id(PadContext) recreates the surface when the grant changes.
        // Reject delayed UIKit deliveries that began under the previous identity.
        private let createdAt=ProcessInfo.processInfo.systemUptime
        func gestureRecognizer(_ gestureRecognizer:UIGestureRecognizer,shouldReceive touch:UITouch)->Bool {
            touch.timestamp>createdAt
        }
        #endif
        var boardUnits=false
        var receive: ((PadTouch) -> Void)?
        private var previous = CGPoint.zero
        override init(frame: CGRect) {
            super.init(frame: frame)
            isMultipleTouchEnabled = true
            backgroundColor = .secondarySystemFill
            layer.cornerRadius = 16
            let hold = UILongPressGestureRecognizer(target:self,action:#selector(holding))
            hold.minimumPressDuration = 0.45; addGestureRecognizer(hold)
            let pan = UIPanGestureRecognizer(target:self,action:#selector(ordinaryPan))
            pan.minimumNumberOfTouches=1
            pan.maximumNumberOfTouches=2
            // Keep long presses from turning into taps. In the no-drag build
            // a resting finger must not steal the pan when it starts moving.
            #if SD_ORDINARY_DRAG
            pan.require(toFail:hold)
            #else
            hold.cancelsTouchesInView=false
            hold.delegate=self
            #endif
            addGestureRecognizer(pan)
            let two=UITapGestureRecognizer(target:self,action:#selector(secondary))
            two.numberOfTouchesRequired=2
            two.require(toFail:pan)
            #if SD_DAILY_MOUSE
            two.require(toFail:hold)
            #endif
            addGestureRecognizer(two)
            let tap=UITapGestureRecognizer(target:self,action:#selector(tapping))
            tap.require(toFail:pan); tap.require(toFail:two); tap.require(toFail:hold)
            addGestureRecognizer(tap)
            #if SD_MENU_MOUSE && os(iOS)
            hold.delegate=self;pan.delegate=self;two.delegate=self;tap.delegate=self
            #endif
            accessibilityLabel = "操作パッド"
        }
        required init?(coder: NSCoder) { nil }
        private func normalized(_ p: CGPoint) -> CGPoint {
            CGPoint(x:p.x/max(1,bounds.width),y:p.y/max(1,bounds.height))
        }
        private func emit(_ value:CGPoint, as event:(CGPoint)->PadTouch) {
            #if SPATIAL_REMOTE_PAD
            guard boardUnits else {receive?(event(value));return}
            guard let points=PadMotion.points(value) else {return}
            receive?(event(points))
            #else
            receive?(event(value))
            #endif
        }
        private func delta(_ g: UIPanGestureRecognizer) -> CGPoint {
            let p = normalized(g.translation(in:self)); g.setTranslation(.zero,in:self); return p
        }
        @objc private func tapping() { receive?(.tap) }
        @objc private func secondary() { receive?(.secondary) }
        // One recognizer owns the entire contact sequence. Never reinterpret
        // a two-finger lift as cursor movement or replay a pre-switch delta.
        private var panMode=0
        private var motionStart:Double=0
        @objc private func ordinaryPan(_ g:UIPanGestureRecognizer) {
            let now=ProcessInfo.processInfo.systemUptime
            if g.state == .began {
                receive?(.scrollBoundary)
                horizontalPan=nil
                panMode=0
                motionStart=now
            }
            guard g.state == .began || g.state == .changed else {
                panMode=0;horizontalPan=nil
                receive?(.scrollBoundary)
                return
            }
            let fingers=g.numberOfTouches
            if fingers==2 && panMode != 3 {
                if panMode==1 {
                    g.setTranslation(.zero,in:self)
                    horizontalPan=nil
                    receive?(.scrollBoundary)
                    panMode=2
                    return
                }
                panMode=2
                scrolling(g)
            } else if fingers==1 && panMode<2 {
                panMode=1
                guard now-motionStart>=0.025 else {g.setTranslation(.zero,in:self);return}
                emit(delta(g),as:PadTouch.move)
            } else {
                panMode=3;horizontalPan=nil
                receive?(.scrollBoundary)
            }
        }
        @objc private func moving(_ g: UIPanGestureRecognizer) {
            #if SD_PERSONAL_MOUSE
            // Send the recognition delta immediately and reset the recognizer
            // translation so the next callback cannot send it a second time.
            if g.state == .began { emit(delta(g),as:PadTouch.move); return }
            #endif
            if g.state == .changed || g.state == .ended { emit(delta(g),as:PadTouch.move) }
            if g.state == .cancelled { receive?(.cancel) }
        }
        #if SD_CURSOR_CONTINUOUS
        private var horizontalPan:Bool?
        #endif
        @objc private func scrolling(_ g: UIPanGestureRecognizer) {
            #if SD_PERSONAL_MOUSE && !SD_POINTER_WINDOW
            // This signal is local only. Keep the last delta of the same pan
            // before discarding any remainder, including on interruption.
            if g.state == .began {receive?(.scrollBoundary)}
            defer {
                if g.state == .ended || g.state == .cancelled || g.state == .failed {
                    receive?(.scrollBoundary)
                }
            }
            #endif
            #if SD_CURSOR_CONTINUOUS
            // Choose in UIKit points before the two axes get different gains.
            // Retain only the axis, never a pending displacement or a grant.
            if g.state == .began {horizontalPan=nil}
            defer {
                if g.state == .ended || g.state == .cancelled || g.state == .failed {
                    horizontalPan=nil
                }
            }
            if g.state == .began || g.state == .changed || g.state == .ended {
                let p=g.translation(in:self)
                g.setTranslation(.zero,in:self)
                guard p.x.isFinite,p.y.isFinite else {return}
                if horizontalPan==nil {
                    guard abs(p.x) != abs(p.y) else {return}
                    horizontalPan=abs(p.x)>abs(p.y)
                }
                let step=horizontalPan==true ? CGPoint(x:p.x,y:0) : CGPoint(x:0,y:p.y)
                if step != .zero {emit(normalized(step),as:PadTouch.scroll)}
            }
            #else
            #if SD_PERSONAL_MOUSE
            // Send the recognition delta immediately and reset the recognizer
            // translation so the next callback cannot send it a second time.
            if g.state == .began { emit(delta(g),as:PadTouch.scroll); return }
            #endif
            if g.state == .changed || g.state == .ended { emit(delta(g),as:PadTouch.scroll) }
            #endif
            if g.state == .cancelled { receive?(.cancel) }
        }
        #if SD_DAILY_MOUSE
        private var dailyOrigin:CGPoint?
        private var dailyRequested=false
        private func endDailyDrag(cancel:Bool) {
            let requested=dailyRequested
            dailyRequested=false;dailyOrigin=nil
            if requested {receive?(cancel ? .cancel : .release)}
        }
        override func willMove(toWindow newWindow:UIWindow?) {
            if newWindow == nil {endDailyDrag(cancel:true)}
            super.willMove(toWindow:newWindow)
        }
        #endif
        @objc private func holding(_ g: UILongPressGestureRecognizer) {
            #if SD_DAILY_MOUSE
            // A stationary hold must not synthesize a down/up click.
            // Commit once, on deliberate motion. Never retry a missed begin.
            switch g.state {
            case .began:
                guard g.numberOfTouches==1 else {endDailyDrag(cancel:true);return}
                dailyOrigin=g.location(in:self)
            case .changed:
                guard let origin=dailyOrigin,g.numberOfTouches==1 else {
                    endDailyDrag(cancel:true);return
                }
                let p=g.location(in:self)
                guard p.x.isFinite,p.y.isFinite else {endDailyDrag(cancel:true);return}
                if !dailyRequested {
                    guard hypot(p.x-origin.x,p.y-origin.y)>=4 else {return}
                    dailyRequested=true
                    previous=p
                    receive?(.hold)
                    return
                }
                let delta=CGPoint(x:p.x-previous.x,y:p.y-previous.y)
                previous=p
                emit(normalized(delta),as:PadTouch.drag)
            case .ended: endDailyDrag(cancel:false)
            case .failed,.cancelled: endDailyDrag(cancel:true)
            default:break
            }
            #else
            let p = normalized(g.location(in:self))
            switch g.state {
            case .began: previous=p; receive?(.hold)
            case .changed:
                emit(CGPoint(x:p.x-previous.x,y:p.y-previous.y),as:PadTouch.drag); previous=p
            case .ended: receive?(.release)
            case .cancelled: receive?(.cancel)
            default: break
            }
            #endif
        }
    }
}
