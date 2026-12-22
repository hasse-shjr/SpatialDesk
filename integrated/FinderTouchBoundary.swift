struct FinderTouchBoundary {
    var ready:Bool {after != nil}
    private var after: Double?
    private var retired: UInt64?
    private var firstAfterWheel: UInt64?
    mutating func receive(_ ticket:UInt64,drained:Bool,uptime:Double) {
        guard ticket != 0 else {after=nil;return}
        guard after==nil,drained,ticket != retired,uptime.isFinite else {return}
        // One beat may already have been in flight before the wheel. Its
        // encrypted echo follows the wheel in FIFO order. A single-flight
        // receiver cannot issue the following beat until it consumes that echo.
        if retired != nil {
            guard let first=firstAfterWheel else {firstAfterWheel=ticket;return}
            guard ticket != first else {return}
        }
        after=uptime
        firstAfterWheel=nil
        retired=nil
    }
    mutating func scrolled(_ ticket:UInt64) {
        after=nil
        firstAfterWheel=nil
        retired=ticket
    }
    mutating func consume(_ began:Double,uptime:Double)->Bool {
        guard let boundary=after,uptime.isFinite,began>boundary,began<=uptime else {return false}
        // Consume even if the radio later rejects this tap. No queued retry.
        after=uptime
        return true
    }
}
