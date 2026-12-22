import Foundation

// TouchSurface reports fractions of its bounds. Convert gesture deltas once,
// before encryption. Buttons already supply points and never use this path.
enum PadMotion {
    static func points(_ delta:CGPoint) -> CGPoint? {
        guard delta.x.isFinite,delta.y.isFinite else {return nil}
        let x=delta.x*600,y=delta.y*310
        let span=max(abs(x),abs(y))
        guard span.isFinite,span>0 else {return nil}
        let d=max(1,span/120)
        return CGPoint(x:min(120,max(-120,x/d)),y:min(120,max(-120,y/d)))
    }
}
