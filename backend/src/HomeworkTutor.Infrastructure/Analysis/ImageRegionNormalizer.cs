using HomeworkTutor.Application.Homework;

namespace HomeworkTutor.Infrastructure.Analysis;

/// <summary>
/// 切图规范化（按页自适应）：
/// - 以模型框为基准，用同页其它框做上下左右邻居约束；
/// - 嵌套/包含的上下题强制在下一题顶边上切开，避免一框串两题；
/// - 多图页严格限制高度，向下扩边不得越过下方邻居。
/// </summary>
internal static class ImageRegionNormalizer
{
    private const double MinH = 0.04;
    private const double MinW = 0.08;
    private const double Gap = 0.012;
    private const double FigureMinH = 0.10;
    private const double FigureMaxHSingle = 0.36;
    private const double FigureMaxHMulti = 0.32;

    public static IReadOnlyList<AnalyzedQuestionDto> Normalize(IReadOnlyList<AnalyzedQuestionDto> questions)
    {
        if (questions.Count == 0) return questions;

        var raw = questions.Select(q => q.ImageRegion).ToArray();
        var regions = new ImageRegionDto?[questions.Count];
        var figureQuestionCount = questions.Count(q =>
            AnalysisJsonParser.NeedsVisualFigure(q.Stem, q.DiagramDescription));

        var badPages = new HashSet<int>();
        foreach (var page in Enumerable.Range(0, questions.Count)
                     .Where(i => raw[i] is not null)
                     .GroupBy(i => raw[i]!.SourceImageIndex))
        {
            var boxes = page.Select(i => raw[i]!).ToList();
            if (boxes.Count >= 2 && LooksLikeSharedBox(boxes))
                badPages.Add(page.Key);
        }

        for (var i = 0; i < questions.Count; i++)
        {
            var r = raw[i];
            if (r is null) continue;
            if (badPages.Contains(r.SourceImageIndex)) continue;

            if (!AnalysisJsonParser.NeedsVisualFigure(questions[i].Stem, questions[i].DiagramDescription))
                continue;
            if (LooksLikePageHeaderBand(r)) continue;

            var pagePeers = CountPeersOnPage(raw, i);
            // 多图页：过高框几乎必串题，直接丢弃
            if (pagePeers > 0 && r.Height >= 0.45) continue;
            if (pagePeers > 0 && r.Width >= 0.78) continue;
            // 整份多道看图题，但本页只出了一个过高框 → 大概率串了上下题
            if (pagePeers == 0 && figureQuestionCount >= 2 && r.Height >= 0.40) continue;

            var cleaned = Clamp01(r);
            if (LooksLikePageHeaderBand(cleaned)) continue;
            if (!IsSane(cleaned)) continue;

            var maxH = pagePeers > 0 || figureQuestionCount >= 2 ? FigureMaxHMulti : FigureMaxHSingle;
            if (cleaned.Height > maxH)
                cleaned = cleaned with { Height = maxH };

            regions[i] = cleaned;
        }

        foreach (var pageGroup in Enumerable.Range(0, questions.Count)
                     .Where(i => regions[i] is not null)
                     .GroupBy(i => regions[i]!.SourceImageIndex))
        {
            var idxs = pageGroup
                .OrderBy(i => regions[i]!.Y)
                .ThenBy(i => regions[i]!.X)
                .ThenBy(i => questions[i].QuestionNo)
                .ToList();

            ClipNestedAndOverlapping(idxs, regions);
            AdaptPage(idxs, regions);
        }

        var list = new List<AnalyzedQuestionDto>(questions.Count);
        for (var i = 0; i < questions.Count; i++)
        {
            var q = questions[i];
            if (regions[i] is null || !IsSane(regions[i]!))
            {
                list.Add(q with { ImageRegion = null });
                continue;
            }

            list.Add(q with { ImageRegion = regions[i] });
        }

        return list;
    }

    /// <summary>
    /// 上下题框嵌套/交叉时，上方框底边切到下方框顶边之上。
    /// 解决：上题 LLM 框已吞掉下题图，导致邻居检测失败、向下继续扩边。
    /// </summary>
    private static void ClipNestedAndOverlapping(List<int> idxs, ImageRegionDto?[] regions)
    {
        if (idxs.Count < 2) return;

        var sorted = idxs
            .Where(i => regions[i] is not null)
            .OrderBy(i => regions[i]!.Y)
            .ThenBy(i => questionsOrderKey(i))
            .ToList();

        for (var a = 0; a < sorted.Count; a++)
        {
            var i = sorted[a];
            var upper = regions[i]!;
            for (var b = a + 1; b < sorted.Count; b++)
            {
                var j = sorted[b];
                var lower = regions[j]!;
                if (HorizontalOverlapRatio(upper, lower) <= 0.10) continue;

                // 下框顶边落在上框内部，或两框纵向 IoU 偏高 → 上框必须在下框顶边前结束
                var upperBottom = upper.Y + upper.Height;
                var nested = lower.Y < upperBottom - 0.01 && lower.Y > upper.Y + 0.02;
                var heavyOverlap = VerticalOverlap(upper, lower) > 0.35;
                if (!nested && !heavyOverlap) continue;

                var maxBottom = lower.Y - Gap;
                if (maxBottom - upper.Y >= MinH && upperBottom > maxBottom)
                {
                    upper = upper with { Height = Math.Max(MinH, maxBottom - upper.Y) };
                    regions[i] = upper;
                }
            }
        }

        double questionsOrderKey(int i) => i;
    }

    private static void AdaptPage(List<int> idxs, ImageRegionDto?[] regions)
    {
        if (idxs.Count == 0) return;

        var snap = idxs.ToDictionary(i => i, i => regions[i]!);
        var multi = idxs.Count >= 2;
        var maxH = multi ? FigureMaxHMulti : FigureMaxHSingle;

        foreach (var i in idxs)
        {
            var r = snap[i];
            var bounds = ComputePeerBounds(i, idxs, snap);

            var rowPeers = idxs.Count(j =>
                j != i && Math.Abs(snap[j].Y - r.Y) < 0.10);
            var maxW = rowPeers switch
            {
                0 => 0.92,
                1 => 0.52,
                2 => 0.36,
                _ => 0.30,
            };

            var roomBelow = bounds.Bottom - (r.Y + r.Height);
            // 有下方邻居时少扩；无邻居也只轻微保底，避免串到下一题
            var padBottomMax = multi ? 0.045 : 0.08;
            var padBottom = AdaptivePad(r.Height, baseRatio: 0.06, min: 0.012, max: padBottomMax);
            if (roomBelow < padBottom)
                padBottom = Math.Max(0, roomBelow * 0.7);

            var padTop = AdaptivePad(r.Height, baseRatio: 0.02, min: 0.003, max: 0.015);
            var padX = AdaptivePad(r.Width, baseRatio: 0.025, min: 0.004, max: 0.018);

            var x = Math.Max(bounds.Left, r.X - padX);
            var y = Math.Max(bounds.Top, r.Y - padTop);
            var right = Math.Min(bounds.Right, r.X + r.Width + padX);
            var bottom = Math.Min(bounds.Bottom, r.Y + r.Height + padBottom);

            var w = Math.Max(MinW, right - x);
            var h = Math.Max(MinH, bottom - y);

            // 过矮：仅在仍有下方空间时补高，绝不越过邻居中线
            if (h < FigureMinH && bounds.Bottom > y + FigureMinH)
            {
                bottom = Math.Min(bounds.Bottom, y + FigureMinH);
                h = Math.Max(MinH, bottom - y);
            }

            if (h < w * 0.40 && bounds.Bottom > y + h)
            {
                var targetH = Math.Min(maxH, Math.Max(h, w * 0.48));
                bottom = Math.Min(bounds.Bottom, y + targetH);
                h = Math.Max(MinH, bottom - y);
            }

            if (w > maxW)
            {
                var cx = x + w / 2.0;
                x = Math.Max(bounds.Left, cx - maxW / 2.0);
                w = Math.Min(maxW, bounds.Right - x);
            }

            x = Math.Clamp(x, bounds.Left, Math.Max(bounds.Left, bounds.Right - MinW));
            y = Math.Clamp(y, bounds.Top, Math.Max(bounds.Top, bounds.Bottom - MinH));
            w = Math.Clamp(w, MinW, Math.Max(MinW, bounds.Right - x));
            h = Math.Clamp(h, MinH, Math.Min(maxH, Math.Max(MinH, bounds.Bottom - y)));

            regions[i] = new ImageRegionDto(r.SourceImageIndex, x, y, w, h);
        }

        ResolveSideBySide(idxs, regions);
        ResolveVerticalStack(idxs, regions, maxH);
    }

    private readonly record struct PeerBounds(double Left, double Top, double Right, double Bottom);

    private static PeerBounds ComputePeerBounds(
        int self,
        List<int> idxs,
        Dictionary<int, ImageRegionDto> snap)
    {
        var me = snap[self];
        var left = 0.0;
        var top = 0.0;
        var right = 1.0;
        var bottom = 1.0;

        foreach (var j in idxs)
        {
            if (j == self) continue;
            var o = snap[j];

            if (o.X > me.X + me.Width * 0.3 && VerticalOverlap(me, o) > 0.15)
            {
                var mid = (me.X + me.Width + o.X) / 2.0;
                right = Math.Min(right, mid - Gap * 0.5);
            }

            if (o.X + o.Width < me.X + me.Width * 0.7 && VerticalOverlap(me, o) > 0.15)
            {
                var mid = (o.X + o.Width + me.X) / 2.0;
                left = Math.Max(left, mid + Gap * 0.5);
            }

            // 下方邻居：只要对方顶边低于本框顶边，且横向重叠，即视为下方约束
            // （旧条件 me.Height*0.25 会在「上框已吞下图」时失效）
            if (o.Y > me.Y + 0.015 && HorizontalOverlapRatio(me, o) > 0.10)
            {
                var cut = o.Y - Gap;
                // 若对方完全在我下方，也可用中线；嵌套时直接切到对方顶边
                if (o.Y >= me.Y + me.Height - 0.01)
                {
                    var mid = (me.Y + me.Height + o.Y) / 2.0;
                    bottom = Math.Min(bottom, mid - Gap * 0.5);
                }
                else
                {
                    bottom = Math.Min(bottom, cut);
                }
            }

            if (o.Y + o.Height < me.Y + me.Height * 0.85 && HorizontalOverlapRatio(me, o) > 0.10)
            {
                if (o.Y + o.Height <= me.Y + 0.02)
                {
                    var mid = (o.Y + o.Height + me.Y) / 2.0;
                    top = Math.Max(top, mid + Gap * 0.5);
                }
                else if (me.Y < o.Y + o.Height)
                {
                    top = Math.Max(top, o.Y + o.Height + Gap);
                }
            }
        }

        if (right - left < MinW)
        {
            left = Math.Max(0, me.X);
            right = Math.Min(1, me.X + Math.Max(me.Width, MinW));
        }

        if (bottom - top < MinH)
        {
            top = Math.Max(0, me.Y);
            bottom = Math.Min(1, me.Y + Math.Max(me.Height, MinH));
        }

        return new PeerBounds(left, top, right, bottom);
    }

    private static double AdaptivePad(double size, double baseRatio, double min, double max) =>
        Math.Clamp(size * baseRatio, min, max);

    private static void ResolveSideBySide(List<int> order, ImageRegionDto?[] regions)
    {
        if (order.Count < 2) return;
        var used = new HashSet<int>();
        foreach (var i in order)
        {
            if (regions[i] is null || used.Contains(i)) continue;
            var row = order
                .Where(j => regions[j] is not null && Math.Abs(regions[j]!.Y - regions[i]!.Y) < 0.10)
                .OrderBy(j => regions[j]!.X)
                .ToList();
            if (row.Count < 2) continue;
            foreach (var j in row) used.Add(j);

            for (var k = 0; k < row.Count; k++)
            {
                var idx = row[k];
                var cur = regions[idx]!;
                var x = cur.X;
                var w = cur.Width;

                if (k > 0)
                {
                    var prev = regions[row[k - 1]]!;
                    var mid = (prev.X + prev.Width + cur.X) / 2.0;
                    var leftBound = mid + Gap * 0.5;
                    if (x < leftBound)
                    {
                        w = Math.Max(MinW, w - (leftBound - x));
                        x = leftBound;
                    }
                }

                if (k + 1 < row.Count)
                {
                    var next = regions[row[k + 1]]!;
                    var mid = (cur.X + cur.Width + next.X) / 2.0;
                    var rightBound = mid - Gap * 0.5;
                    if (x + w > rightBound)
                        w = Math.Max(MinW, rightBound - x);
                }

                regions[idx] = cur with { X = x, Width = Math.Clamp(w, MinW, 1 - x) };
            }
        }
    }

    private static void ResolveVerticalStack(List<int> order, ImageRegionDto?[] regions, double maxH)
    {
        var sorted = order
            .Where(i => regions[i] is not null)
            .OrderBy(i => regions[i]!.Y)
            .ThenBy(i => regions[i]!.X)
            .ToList();

        for (var k = 0; k < sorted.Count; k++)
        {
            var i = sorted[k];
            var cur = regions[i]!;
            var y = cur.Y;
            var h = cur.Height;

            if (k + 1 < sorted.Count)
            {
                var next = regions[sorted[k + 1]]!;
                if (HorizontalOverlapRatio(cur, next) > 0.10)
                {
                    var maxBottom = next.Y - Gap;
                    if (y + h > maxBottom)
                        h = Math.Max(MinH, maxBottom - y);
                }
            }

            if (k > 0)
            {
                var prev = regions[sorted[k - 1]]!;
                var prevBottom = prev.Y + prev.Height;
                if (HorizontalOverlapRatio(cur, prev) > 0.10 &&
                    Math.Abs(prev.Y - y) > 0.02 &&
                    y < prevBottom + Gap)
                {
                    y = Math.Min(0.95, prevBottom + Gap);
                    h = Math.Max(MinH, Math.Min(h, 1 - y));
                    if (k + 1 < sorted.Count)
                    {
                        var next = regions[sorted[k + 1]]!;
                        if (HorizontalOverlapRatio(cur, next) > 0.10)
                        {
                            var maxBottom = next.Y - Gap;
                            if (y + h > maxBottom)
                                h = Math.Max(MinH, maxBottom - y);
                        }
                    }
                }
            }

            regions[i] = cur with { Y = y, Height = Math.Clamp(h, MinH, Math.Min(maxH, 1 - y)) };
        }
    }

    private static int CountPeersOnPage(ImageRegionDto?[] raw, int i)
    {
        var page = raw[i]!.SourceImageIndex;
        return Enumerable.Range(0, raw.Length)
            .Count(j => j != i && raw[j] is not null && raw[j]!.SourceImageIndex == page);
    }

    private static ImageRegionDto Clamp01(ImageRegionDto r)
    {
        var x = Math.Clamp(r.X, 0, 0.95);
        var y = Math.Clamp(r.Y, 0, 0.95);
        var w = Math.Clamp(r.Width, MinW, 1 - x);
        var h = Math.Clamp(r.Height, MinH, 1 - y);
        return new ImageRegionDto(Math.Max(0, r.SourceImageIndex), x, y, w, h);
    }

    private static bool LooksLikePageHeaderBand(ImageRegionDto r)
    {
        if (r.Y <= 0.08 && r.Y + r.Height <= 0.18) return true;
        if (r.Y <= 0.06 && r.Height <= 0.12) return true;
        return false;
    }

    private static bool LooksLikeSharedBox(IReadOnlyList<ImageRegionDto> boxes)
    {
        if (boxes.Count < 2) return false;
        var highIouPairs = 0;
        var pairs = 0;
        for (var a = 0; a < boxes.Count; a++)
        for (var b = a + 1; b < boxes.Count; b++)
        {
            pairs++;
            if (IoU(boxes[a], boxes[b]) >= 0.55)
                highIouPairs++;
        }

        return highIouPairs >= Math.Max(1, (int)Math.Ceiling(pairs * 0.5));
    }

    private static double IoU(ImageRegionDto a, ImageRegionDto b)
    {
        var ax2 = a.X + a.Width;
        var ay2 = a.Y + a.Height;
        var bx2 = b.X + b.Width;
        var by2 = b.Y + b.Height;
        var ix1 = Math.Max(a.X, b.X);
        var iy1 = Math.Max(a.Y, b.Y);
        var ix2 = Math.Min(ax2, bx2);
        var iy2 = Math.Min(ay2, by2);
        var iw = ix2 - ix1;
        var ih = iy2 - iy1;
        if (iw <= 0 || ih <= 0) return 0;
        var inter = iw * ih;
        var uni = a.Width * a.Height + b.Width * b.Height - inter;
        return uni <= 0 ? 0 : inter / uni;
    }

    private static double HorizontalOverlapRatio(ImageRegionDto a, ImageRegionDto b)
    {
        var overlap = Math.Min(a.X + a.Width, b.X + b.Width) - Math.Max(a.X, b.X);
        if (overlap <= 0) return 0;
        return overlap / Math.Min(a.Width, b.Width);
    }

    private static double VerticalOverlap(ImageRegionDto a, ImageRegionDto b)
    {
        var overlap = Math.Min(a.Y + a.Height, b.Y + b.Height) - Math.Max(a.Y, b.Y);
        if (overlap <= 0) return 0;
        return overlap / Math.Min(a.Height, b.Height);
    }

    private static bool IsSane(ImageRegionDto r) =>
        r.Width >= MinW && r.Height >= MinH && r.Y < 0.96 && r.X < 0.95;
}

