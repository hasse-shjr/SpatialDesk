import CoreGraphics
import Foundation
import os

enum CaptureRate: Int32, CaseIterable {
    case ten = 10, twenty = 20, thirty = 30
}

// Coordinates in the encoded surface, measured from its top-left; Quartz screen points may be negative.
nonisolated struct CaptureMapping: Equatable, Sendable {
    let contentUV: CGRect
    let screen: CGRect

    init?(contentUV: CGRect, screen: CGRect) {
        for rect in [contentUV, screen] {
            let finiteOrigin = rect.origin.x.isFinite && rect.origin.y.isFinite
            let finiteSize = rect.size.width.isFinite && rect.size.height.isFinite
            guard finiteOrigin, finiteSize, rect.size.width > 0, rect.size.height > 0,
                  rect.maxX.isFinite, rect.maxY.isFinite,
                  rect.maxX > rect.minX, rect.maxY > rect.minY else { return nil }
        }
        guard contentUV.minX >= 0, contentUV.minY >= 0,
            contentUV.maxX <= 1.001, contentUV.maxY <= 1.001 else { return nil }
        self.contentUV = contentUV
        self.screen = screen
    }

    func point(u: Double, v: Double) -> CGPoint? {
        guard u.isFinite, v.isFinite, (0...1).contains(u), (0...1).contains(v),
              u >= contentUV.minX, u <= contentUV.maxX, v >= contentUV.minY, v <= contentUV.maxY else { return nil }
        let x = (u - contentUV.minX) / contentUV.width
        let y = (v - contentUV.minY) / contentUV.height
        // Keep the far edge inside the target after float transport or pixel rounding.
        let lastX = screen.maxX - min(0.5, screen.width / 2)
        let lastY = screen.maxY - min(0.5, screen.height / 2)
        return CGPoint(x: min(lastX, screen.minX + x * screen.width),
                       y: min(lastY, screen.minY + y * screen.height))
    }
}

nonisolated struct CapturedFrame: Sendable {
    let image: CGImage
    let uptimeNS: UInt64
    var mapping: CaptureMapping? = nil
}

// Read only once per reporting interval. Capture callbacks never log.
nonisolated final class CaptureCounts: Sendable {
    private let counts = OSAllocatedUnfairLock(initialState: (frames: 0, dropped: 0))
    func capture() { counts.withLock { $0.frames += 1 } }
    func drop() { counts.withLock { $0.dropped += 1 } }
    func take() -> (frames: Int, dropped: Int) {
        counts.withLock { let value = $0; $0 = (0, 0); return value }
    }
}

nonisolated enum JPEGWire {
    // APP15 contains "SD01" and a big-endian CLOCK_UPTIME_RAW nanosecond stamp.
    static func packet(_ jpeg: Data, stamp: UInt64) -> Data? {
        guard jpeg.count >= 2, jpeg.starts(with: [0xff, 0xd8]), jpeg.count <= 4 * 1024 * 1024 - 16 else { return nil }
        var length = UInt32(jpeg.count + 16).bigEndian
        var time = stamp.bigEndian
        var packet = Data(capacity: jpeg.count + 20)
        withUnsafeBytes(of: &length) { packet.append(contentsOf: $0) }
        packet.append(contentsOf: [0xff, 0xd8, 0xff, 0xef, 0, 14, 83, 68, 48, 49])
        withUnsafeBytes(of: &time) { packet.append(contentsOf: $0) }
        packet.append(jpeg.dropFirst(2))
        return packet
    }
}
