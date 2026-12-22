import Foundation
import simd

enum PadError: Error { case overload }

struct PhoneAttitude {
    private var center: simd_quatd?
    private var filtered = simd_quatd(angle: 0, axis: SIMD3(0,0,1))
    private var lastTime: Double?
    private var frozen: simd_quatd?
    var locked = false
    mutating func reset() { self = Self() }
    mutating func sample(_ raw: SIMD4<Double>, time: Double, now: Double, gain: Double,
                         precise: Bool) -> (q: [Double], reset: Bool)? {
        let size = simd_length_squared(raw)
        guard time.isFinite, now.isFinite, time <= now+0.005, now-time < 0.2,
              lastTime.map({ time > $0 }) ?? true, (0.98...1.02).contains(size) else { return nil }
        let attitude = simd_quatd(vector: simd_normalize(raw))
        let first = center == nil
        if first { center = attitude }
        var delta = (center!.inverse * attitude).normalized
        if delta.real < 0 { delta = simd_quatd(vector: -delta.vector) }
        let factor = min(2, max(0.2, gain)) * (precise ? 0.35 : 1)
        let angle = min(Double.pi, delta.angle * factor)
        let target = angle > 1e-8 ? simd_quatd(angle: angle, axis: delta.axis) : delta
        let dt = lastTime.map { time-$0 } ?? 0
        if !locked {
            frozen = nil
            let gap = 2 * acos(min(1, abs(simd_dot(filtered.vector,target.vector))))
            if gap > 0.0015 {
                filtered = simd_slerp(filtered,target,1-exp(-dt/(precise ? 0.045 : 0.018))).normalized
            }
        } else if frozen == nil { frozen = filtered }
        lastTime = time
        let v = (frozen ?? filtered).vector
        return ([v.x,v.y,v.z,v.w], first)
    }
}

struct PosePacket {
    let number: Int, q: [Double], reset: Bool, time: Double
    func payload(epoch: Int) -> [String:Any] {
        ["epoch":epoch,"n":number,"angle":0,"reset":reset,"q":q]
    }
}
struct PadCommand {
    var mode: String, action: String, slot: Int, x: Double, y: Double, text: String, aim: Int, time: Double
    var inputLease: String? = nil
    func payload(epoch: Int, sequence: Int) -> [String:Any] {
        var data: [String:Any] = ["epoch":epoch,"seq":sequence,"mode":mode,"action":action,"slot":slot,
         "x":x,"y":y,"text":text,"n":aim]
        if let inputLease { data["inputLease"] = inputLease }
        return data
    }
}
enum PadPacket { case pose(PosePacket), action(PadCommand), cancel, status }

struct Outbox {
    private(set) var packets: [PadPacket] = []
    mutating func append(_ next: PadPacket) throws {
        if case let .pose(p) = next, !p.reset, case let .pose(previous)? = packets.last, !previous.reset {
            packets[packets.count-1] = next
            return
        }
        if case var .action(c) = next, ["move","dragMove","scroll"].contains(c.action),
           c.mode == "app", case let .action(prior)? = packets.last,
           c.slot == prior.slot, c.mode == prior.mode, c.action == prior.action {
            c.time = min(c.time,prior.time)
            c.inputLease = prior.inputLease
            c.x = min(120,max(-120,c.x+prior.x)); c.y = min(120,max(-120,c.y+prior.y))
            packets[packets.count-1] = .action(c)
            return
        }
        guard packets.count < 24 else { throw PadError.overload }
        packets.append(next)
    }
    mutating func take() -> PadPacket? { packets.isEmpty ? nil : packets.removeFirst() }
    mutating func clear() { packets.removeAll(keepingCapacity: true) }
}

func textAllowed(_ text: String) -> Bool {
    !text.isEmpty && text.utf8.count <= 256 && !text.unicodeScalars.contains { $0.value < 32 }
}
