import SwiftUI

/// The footprint trail at the bottom of the onboarding (same idea as Windows): a dotted path through
/// the steps, footprints on the part already walked, and the agent walking to the current step.
/// Earlier steps can be clicked.
struct TrailView: View {
    let labels: [String]
    let step: Int
    var onTap: (Int) -> Void

    @State private var progress: Double = 0

    var body: some View {
        GeometryReader { geo in
            let pts = TrailGeometry.stops(in: geo.size, count: labels.count)
            ZStack(alignment: .topLeading) {
                TrailCanvas(stops: pts, animatableData: progress)
                ForEach(Array(labels.enumerated()), id: \.offset) { i, label in
                    let p = pts[i]
                    Button { if i < step { onTap(i) } } label: {
                        VStack(spacing: 6) {
                            Ellipse()
                                .strokeBorder(i <= step ? Theme.accent : Theme.trail, lineWidth: 2)
                                .background(Ellipse().fill(Theme.win))
                                .frame(width: i == step ? 34 : 28, height: i == step ? 14 : 11)
                            Text(label)
                                .font(.system(size: 13, weight: i == step ? .semibold : .medium))
                                .foregroundStyle(i == step ? Theme.ink : (i < step ? Theme.accent : Theme.muted))
                                .fixedSize()
                        }
                    }
                    .buttonStyle(.plain)
                    .disabled(i >= step)
                    .position(x: p.x, y: p.y + 12)
                }
                let walker = TrailGeometry.point(at: progress, stops: pts)
                Image(ns: Assets.mascot("spy-walk"))
                    .resizable().scaledToFit().frame(height: 46)
                    .position(x: walker.x, y: walker.y - 26)
            }
        }
        .frame(height: 92)
        .onAppear { progress = Double(step) }
        .onChange(of: step) { _, new in withAnimation(.easeInOut(duration: 0.9)) { progress = Double(new) } }
    }
}

/// Positions along the trail. Progress p is in "steps": 0 = first stop, 1 = second...
enum TrailGeometry {
    static func stops(in size: CGSize, count: Int) -> [CGPoint] {
        let ys: [CGFloat] = [0.62, 0.50, 0.44, 0.52]
        return (0..<count).map { i in
            let x = size.width * (0.12 + 0.76 * CGFloat(i) / CGFloat(max(count - 1, 1)))
            return CGPoint(x: x, y: size.height * ys[i % ys.count])
        }
    }

    /// Point on a gentle wave between stop i and i+1.
    static func point(at p: Double, stops: [CGPoint]) -> CGPoint {
        guard stops.count > 1 else { return stops.first ?? .zero }
        let clamped = max(0, min(Double(stops.count - 1), p))
        let i = min(Int(clamped), stops.count - 2)
        let t = CGFloat(clamped - Double(i))
        let a = stops[i], b = stops[i + 1]
        let wave = sin(t * .pi) * (i % 2 == 0 ? -10 : 8)
        return CGPoint(x: a.x + (b.x - a.x) * t, y: a.y + (b.y - a.y) * t + wave)
    }
}

/// Dotted path + footprints, animatable through `animatableData` (the walked progress).
struct TrailCanvas: View, Animatable {
    let stops: [CGPoint]
    var animatableData: Double

    var body: some View {
        Canvas { ctx, _ in
            let total = Double(max(stops.count - 1, 1))
            // dotted path for the whole trail
            var dots = Path()
            var p = 0.0
            while p <= total {
                let pt = TrailGeometry.point(at: p, stops: stops)
                dots.addEllipse(in: CGRect(x: pt.x - 1.3, y: pt.y - 1.3, width: 2.6, height: 2.6))
                p += 0.025
            }
            ctx.fill(dots, with: .color(Theme.trail))
            // footprints on the walked part, left/right alternating
            var feet = Path()
            var q = 0.04, left = true
            while q <= animatableData {
                let a = TrailGeometry.point(at: q, stops: stops)
                let b = TrailGeometry.point(at: q + 0.01, stops: stops)
                let angle = atan2(b.y - a.y, b.x - a.x)
                let off: CGFloat = left ? -3.5 : 3.5
                let c = CGPoint(x: a.x - sin(angle) * off, y: a.y + cos(angle) * off)
                feet.addPath(Path(ellipseIn: CGRect(x: -4.4, y: -2.9, width: 8.8, height: 5.8))
                    .applying(CGAffineTransform(rotationAngle: angle).concatenating(CGAffineTransform(translationX: c.x, y: c.y))))
                q += 0.075
                left.toggle()
            }
            ctx.fill(feet, with: .color(Theme.accent.opacity(0.75)))
        }
        .allowsHitTesting(false)
    }
}
