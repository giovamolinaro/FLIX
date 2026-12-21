using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

public static class IconFrames
{
    public static Bitmap Load(string path)
    {
        using (var image = Image.FromFile(path))
        {
            var bitmap = new Bitmap(image.Width, image.Height, PixelFormat.Format32bppArgb);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.Clear(Color.Transparent);
                graphics.DrawImage(image, 0, 0, image.Width, image.Height);
            }
            return bitmap;
        }
    }

    public static Bitmap LargestFrame(string icoPath)
    {
        byte[] data = File.ReadAllBytes(icoPath);
        if (data.Length < 6 || BitConverter.ToUInt16(data, 0) != 0 || BitConverter.ToUInt16(data, 2) != 1)
            throw new InvalidDataException("ICO non valido: " + icoPath);
        int count = BitConverter.ToUInt16(data, 4);
        int best = -1;
        int bestSize = -1;
        int bestOffset = 0;
        int bestLength = 0;
        for (int i = 0; i < count; i++)
        {
            int entry = 6 + 16 * i;
            int width = data[entry] == 0 ? 256 : data[entry];
            int length = BitConverter.ToInt32(data, entry + 8);
            int offset = BitConverter.ToInt32(data, entry + 12);
            if (width > bestSize && offset >= 0 && length > 8 && offset + length <= data.Length
                && data[offset] == 0x89 && data[offset + 1] == 0x50)
            {
                best = i;
                bestSize = width;
                bestOffset = offset;
                bestLength = length;
            }
        }
        if (best < 0) throw new InvalidDataException("Frame PNG assente: " + icoPath);
        byte[] png = new byte[bestLength];
        Buffer.BlockCopy(data, bestOffset, png, 0, bestLength);
        using (var stream = new MemoryStream(png))
        using (var image = Image.FromStream(stream))
        {
            var bitmap = new Bitmap(image.Width, image.Height, PixelFormat.Format32bppArgb);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.Clear(Color.Transparent);
                graphics.DrawImage(image, 0, 0, image.Width, image.Height);
            }
            return bitmap;
        }
    }

    public static Bitmap CropAlpha(Bitmap source, byte threshold)
    {
        var pixels = Read(source);
        int minX = source.Width;
        int minY = source.Height;
        int maxX = -1;
        int maxY = -1;
        for (int y = 0; y < source.Height; y++)
        {
            for (int x = 0; x < source.Width; x++)
            {
                if (pixels.Bytes[Index(pixels, x, y) + 3] < threshold) continue;
                if (x < minX) minX = x;
                if (y < minY) minY = y;
                if (x > maxX) maxX = x;
                if (y > maxY) maxY = y;
            }
        }
        if (maxX < 0) throw new InvalidDataException("Il disegno non ha pixel visibili.");
        int width = maxX - minX + 1;
        int height = maxY - minY + 1;
        var cropped = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        var target = Read(cropped);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int from = Index(pixels, x + minX, y + minY);
                int to = Index(target, x, y);
                target.Bytes[to] = pixels.Bytes[from];
                target.Bytes[to + 1] = pixels.Bytes[from + 1];
                target.Bytes[to + 2] = pixels.Bytes[from + 2];
                target.Bytes[to + 3] = pixels.Bytes[from + 3];
            }
        }
        Write(cropped, target);
        return cropped;
    }

    public static int MenuLongSide(int canvas)
    {
        if (canvas <= 32) return canvas;
        if (canvas <= 64) return canvas - 1;
        return canvas - Math.Max(2, (int)Math.Round(canvas * 0.06));
    }

    public static Bitmap Place(Bitmap source, int canvas, int longSide, bool crisp)
    {
        int width;
        int height;
        if (source.Width >= source.Height)
        {
            width = longSide;
            height = Math.Max(1, (int)Math.Round(longSide * (double)source.Height / source.Width));
        }
        else
        {
            height = longSide;
            width = Math.Max(1, (int)Math.Round(longSide * (double)source.Width / source.Height));
        }
        if (width > canvas) width = canvas;
        if (height > canvas) height = canvas;
        var frame = new Bitmap(canvas, canvas, PixelFormat.Format32bppArgb);
        var target = Read(frame);
        Clear(target);
        var raster = Read(source);
        int originX = (canvas - width) / 2;
        int originY = (canvas - height) / 2;
        bool upscale = width > source.Width || height > source.Height;
        if (upscale) Bicubic(raster, target, originX, originY, width, height);
        else Area(raster, target, originX, originY, width, height);
        if (crisp && canvas <= 48) Sharpen(target, 0.42f);
        if (crisp) SteepenAlpha(target, canvas <= 48);
        Write(frame, target);
        return frame;
    }

    public static Bitmap PngFrame(string icoPath, int size)
    {
        byte[] data = File.ReadAllBytes(icoPath);
        if (data.Length < 6 || BitConverter.ToUInt16(data, 0) != 0 || BitConverter.ToUInt16(data, 2) != 1)
            throw new InvalidDataException("ICO non valido: " + icoPath);
        int count = BitConverter.ToUInt16(data, 4);
        for (int i = 0; i < count; i++)
        {
            int entry = 6 + 16 * i;
            int width = data[entry] == 0 ? 256 : data[entry];
            int length = BitConverter.ToInt32(data, entry + 8);
            int offset = BitConverter.ToInt32(data, entry + 12);
            if (width != size || offset < 0 || length < 8 || offset + length > data.Length) continue;
            if (data[offset] != 0x89 || data[offset + 1] != 0x50) continue;
            byte[] png = new byte[length];
            Buffer.BlockCopy(data, offset, png, 0, length);
            using (var stream = new MemoryStream(png))
            using (var image = Image.FromStream(stream))
            {
                var bitmap = new Bitmap(image.Width, image.Height, PixelFormat.Format32bppArgb);
                using (var graphics = Graphics.FromImage(bitmap))
                {
                    graphics.Clear(Color.Transparent);
                    graphics.DrawImage(image, 0, 0, image.Width, image.Height);
                }
                return bitmap;
            }
        }
        throw new InvalidDataException("Frame PNG " + size + " assente: " + icoPath);
    }

    public static Bitmap UniformInk(Bitmap source, Color ink)
    {
        var frame = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb);
        var src = Read(source);
        var dst = Read(frame);
        Clear(dst);
        for (int i = 0; i < src.Width * src.Height; i++)
        {
            int offset = i * 4;
            if (src.Bytes[offset + 3] < 48) continue;
            dst.Bytes[offset] = ink.B;
            dst.Bytes[offset + 1] = ink.G;
            dst.Bytes[offset + 2] = ink.R;
            dst.Bytes[offset + 3] = 255;
        }
        Write(frame, dst);
        return frame;
    }

    public static Bitmap MenuSmall(Bitmap source, int canvas)
    {
        int work = canvas * 2;
        int longSide = MenuLongSide(canvas) * 2;
        if (longSide > work) longSide = work;
        var scaled = Place(source, work, longSide, false);
        var pixels = Read(scaled);
        FlattenBadge(pixels);
        SeparateSymbol(pixels);
        HintSymbol(pixels);
        Write(scaled, pixels);
        var frame = DownsampleCrisp(scaled, canvas);
        scaled.Dispose();
        RepairSmall(frame);
        CleanBadgeSpecks(frame);
        return frame;
    }

    public static string Audit(Bitmap bitmap)
    {
        var pixels = Read(bitmap);
        int partial = 0;
        int opaque = 0;
        int clear = 0;
        int edgeOpaque = 0;
        int width = bitmap.Width;
        int height = bitmap.Height;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int alpha = pixels.Bytes[Index(pixels, x, y) + 3];
                if (alpha == 0) clear++;
                else if (alpha == 255) opaque++;
                else partial++;
                if ((x == 0 || y == 0 || x == width - 1 || y == height - 1) && alpha > 0) edgeOpaque++;
            }
        }
        return bitmap.Width + " opaque=" + opaque + " clear=" + clear + " partial=" + partial + " edgeInk=" + edgeOpaque;
    }

    public static Bitmap Monogram(Bitmap source, int canvas)
    {
        int ring = Math.Max(1, (int)Math.Round(canvas / 32.0));
        int bodyMax = canvas - 2 * ring;
        if (bodyMax < 4) bodyMax = canvas;
        int width;
        int height;
        if (source.Width >= source.Height)
        {
            width = bodyMax;
            height = Math.Max(1, (int)Math.Round(bodyMax * (double)source.Height / source.Width));
        }
        else
        {
            height = bodyMax;
            width = Math.Max(1, (int)Math.Round(bodyMax * (double)source.Width / source.Height));
        }
        var frame = new Bitmap(canvas, canvas, PixelFormat.Format32bppArgb);
        var target = Read(frame);
        Clear(target);
        var raster = Read(source);
        int originX = (canvas - width) / 2;
        int originY = (canvas - height) / 2;
        Area(raster, target, originX, originY, width, height);
        var body = new byte[canvas * canvas];
        for (int i = 0; i < body.Length; i++)
            body[i] = SolidStroke(target.Bytes[i * 4 + 3], canvas);
        byte[] edge = Dilate(body, canvas, canvas, ring);
        for (int i = 0; i < body.Length; i++)
        {
            int bodyA = body[i];
            int ringA = edge[i];
            int offset = i * 4;
            if (bodyA == 0 && ringA == 0)
            {
                target.Bytes[offset] = 0;
                target.Bytes[offset + 1] = 0;
                target.Bytes[offset + 2] = 0;
                target.Bytes[offset + 3] = 0;
                continue;
            }
            int cover = bodyA + ringA * (255 - bodyA) / 255;
            if (cover <= 0)
            {
                target.Bytes[offset] = 0;
                target.Bytes[offset + 1] = 0;
                target.Bytes[offset + 2] = 0;
                target.Bytes[offset + 3] = 0;
                continue;
            }
            int darkWeight = ringA * (255 - bodyA) / 255;
            byte mixed = (byte)((255 * bodyA + 12 * darkWeight) / cover);
            target.Bytes[offset] = mixed;
            target.Bytes[offset + 1] = mixed;
            target.Bytes[offset + 2] = mixed;
            target.Bytes[offset + 3] = (byte)cover;
        }
        Write(frame, target);
        return frame;
    }

    public static void WriteIco(string path, IReadOnlyList<Bitmap> frames)
    {
        var pngs = new List<byte[]>(frames.Count);
        foreach (Bitmap frame in frames)
        {
            using (var stream = new MemoryStream())
            {
                frame.Save(stream, ImageFormat.Png);
                pngs.Add(stream.ToArray());
            }
        }
        using (var output = new MemoryStream())
        using (var writer = new BinaryWriter(output))
        {
            writer.Write((ushort)0);
            writer.Write((ushort)1);
            writer.Write((ushort)frames.Count);
            int offset = 6 + 16 * frames.Count;
            for (int i = 0; i < frames.Count; i++)
            {
                int size = frames[i].Width;
                byte dim = size >= 256 ? (byte)0 : (byte)size;
                writer.Write(dim);
                writer.Write(dim);
                writer.Write((byte)0);
                writer.Write((byte)0);
                writer.Write((ushort)1);
                writer.Write((ushort)32);
                writer.Write(pngs[i].Length);
                writer.Write(offset);
                offset += pngs[i].Length;
            }
            for (int i = 0; i < pngs.Count; i++) writer.Write(pngs[i]);
            writer.Flush();
            File.WriteAllBytes(path, output.ToArray());
        }
    }

    public static void SavePlate(Bitmap bitmap, Color back, string path, int scale)
    {
        using (var plate = new Bitmap(bitmap.Width * scale, bitmap.Height * scale, PixelFormat.Format32bppArgb))
        using (var graphics = Graphics.FromImage(plate))
        {
            graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            graphics.PixelOffsetMode = PixelOffsetMode.Half;
            graphics.Clear(back);
            graphics.DrawImage(bitmap, 0, 0, plate.Width, plate.Height);
            plate.Save(path, ImageFormat.Png);
        }
    }

    public static string Describe(Bitmap bitmap)
    {
        var pixels = Read(bitmap);
        int minX = bitmap.Width;
        int minY = bitmap.Height;
        int maxX = -1;
        int maxY = -1;
        int ink = 0;
        int opaque = 0;
        int corners = 0;
        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                int alpha = pixels.Bytes[Index(pixels, x, y) + 3];
                if ((x == 0 || x == bitmap.Width - 1) && (y == 0 || y == bitmap.Height - 1) && alpha == 0) corners++;
                if (alpha < 24) continue;
                ink++;
                if (alpha > 200) opaque++;
                if (x < minX) minX = x;
                if (y < minY) minY = y;
                if (x > maxX) maxX = x;
                if (y > maxY) maxY = y;
            }
        }
        if (maxX < 0) return bitmap.Width + " empty corners=" + corners;
        int boxW = maxX - minX + 1;
        int boxH = maxY - minY + 1;
        return bitmap.Width + " bbox=" + boxW + "x" + boxH
            + " occ=" + (100.0 * boxW / bitmap.Width).ToString("0.0") + "x" + (100.0 * boxH / bitmap.Height).ToString("0.0")
            + " ink=" + ink + " opaque=" + opaque + " clearCorners=" + corners;
    }

    static byte SolidStroke(byte alpha, int canvas)
    {
        if (canvas >= 128)
        {
            if (alpha < 8) return 0;
            return alpha;
        }
        if (alpha < 36) return 0;
        if (alpha > 110) return 255;
        return (byte)Math.Min(255, alpha * 2);
    }

    static byte[] Dilate(byte[] alpha, int width, int height, int times)
    {
        byte[] current = alpha;
        for (int pass = 0; pass < times; pass++)
        {
            var next = new byte[current.Length];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    byte max = 0;
                    for (int oy = -1; oy <= 1; oy++)
                    {
                        int sy = y + oy;
                        if (sy < 0 || sy >= height) continue;
                        for (int ox = -1; ox <= 1; ox++)
                        {
                            int sx = x + ox;
                            if (sx < 0 || sx >= width) continue;
                            byte value = current[sy * width + sx];
                            if (value > max) max = value;
                        }
                    }
                    next[y * width + x] = max;
                }
            }
            current = next;
        }
        return current;
    }

    static void Area(Pixels source, Pixels target, int originX, int originY, int width, int height)
    {
        double scaleX = (double)source.Width / width;
        double scaleY = (double)source.Height / height;
        for (int y = 0; y < height; y++)
        {
            double top = y * scaleY;
            double bottom = (y + 1) * scaleY;
            for (int x = 0; x < width; x++)
            {
                double left = x * scaleX;
                double right = (x + 1) * scaleX;
                double blue = 0;
                double green = 0;
                double red = 0;
                double alpha = 0;
                double weight = 0;
                int y0 = (int)Math.Floor(top);
                int y1 = (int)Math.Ceiling(bottom) - 1;
                int x0 = (int)Math.Floor(left);
                int x1 = (int)Math.Ceiling(right) - 1;
                if (y1 < y0) y1 = y0;
                if (x1 < x0) x1 = x0;
                for (int sy = y0; sy <= y1 && sy < source.Height; sy++)
                {
                    if (sy < 0) continue;
                    double row = Overlap(top, bottom, sy, sy + 1);
                    if (row <= 0) continue;
                    for (int sx = x0; sx <= x1 && sx < source.Width; sx++)
                    {
                        if (sx < 0) continue;
                        double column = Overlap(left, right, sx, sx + 1);
                        if (column <= 0) continue;
                        double cover = row * column;
                        int index = Index(source, sx, sy);
                        double pixelAlpha = source.Bytes[index + 3] / 255.0;
                        blue += source.Bytes[index] * pixelAlpha * cover;
                        green += source.Bytes[index + 1] * pixelAlpha * cover;
                        red += source.Bytes[index + 2] * pixelAlpha * cover;
                        alpha += pixelAlpha * cover;
                        weight += cover;
                    }
                }
                int destination = Index(target, originX + x, originY + y);
                if (weight <= 0 || alpha <= 0)
                {
                    target.Bytes[destination] = 0;
                    target.Bytes[destination + 1] = 0;
                    target.Bytes[destination + 2] = 0;
                    target.Bytes[destination + 3] = 0;
                    continue;
                }
                double straight = alpha / weight;
                target.Bytes[destination] = ByteChannel(blue / alpha);
                target.Bytes[destination + 1] = ByteChannel(green / alpha);
                target.Bytes[destination + 2] = ByteChannel(red / alpha);
                target.Bytes[destination + 3] = ByteChannel(straight * 255.0);
            }
        }
    }

    static void Bicubic(Pixels source, Pixels target, int originX, int originY, int width, int height)
    {
        using (var sourceBitmap = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb))
        using (var scaled = new Bitmap(width, height, PixelFormat.Format32bppArgb))
        {
            Write(sourceBitmap, source);
            using (var graphics = Graphics.FromImage(scaled))
            {
                graphics.CompositingMode = CompositingMode.SourceCopy;
                graphics.CompositingQuality = CompositingQuality.HighQuality;
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                graphics.Clear(Color.Transparent);
                graphics.DrawImage(sourceBitmap, new Rectangle(0, 0, width, height));
            }
            var scaledPixels = Read(scaled);
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int from = Index(scaledPixels, x, y);
                    int to = Index(target, originX + x, originY + y);
                    target.Bytes[to] = scaledPixels.Bytes[from];
                    target.Bytes[to + 1] = scaledPixels.Bytes[from + 1];
                    target.Bytes[to + 2] = scaledPixels.Bytes[from + 2];
                    target.Bytes[to + 3] = scaledPixels.Bytes[from + 3];
                }
            }
        }
    }

    static void Sharpen(Pixels pixels, float amount)
    {
        var copy = (byte[])pixels.Bytes.Clone();
        for (int y = 1; y < pixels.Height - 1; y++)
        {
            for (int x = 1; x < pixels.Width - 1; x++)
            {
                int index = Index(pixels, x, y);
                if (copy[index + 3] < 40) continue;
                for (int channel = 0; channel < 3; channel++)
                {
                    int center = copy[index + channel];
                    int neighbors = copy[Index(pixels, x - 1, y) + channel]
                        + copy[Index(pixels, x + 1, y) + channel]
                        + copy[Index(pixels, x, y - 1) + channel]
                        + copy[Index(pixels, x, y + 1) + channel];
                    int value = (int)Math.Round(center + amount * (center - neighbors / 4.0));
                    pixels.Bytes[index + channel] = (byte)Math.Max(0, Math.Min(255, value));
                }
            }
        }
    }

    static void SteepenAlpha(Pixels pixels, bool menu)
    {
        int floor = menu ? 20 : 8;
        int ceiling = menu ? 196 : 236;
        for (int i = 3; i < pixels.Bytes.Length; i += 4)
        {
            int alpha = pixels.Bytes[i];
            if (alpha < floor)
            {
                pixels.Bytes[i - 3] = 0;
                pixels.Bytes[i - 2] = 0;
                pixels.Bytes[i - 1] = 0;
                pixels.Bytes[i] = 0;
                continue;
            }
            if (alpha > ceiling) pixels.Bytes[i] = 255;
        }
    }

    static double Overlap(double start, double end, int pixel, int next)
    {
        double left = start > pixel ? start : pixel;
        double right = end < next ? end : next;
        return right > left ? right - left : 0;
    }

    static byte ByteChannel(double value)
    {
        if (value <= 0) return 0;
        if (value >= 255) return 255;
        return (byte)Math.Round(value);
    }

    static void FlattenBadge(Pixels pixels)
    {
        int minX;
        int minY;
        int maxX;
        int maxY;
        if (!OpaqueBox(pixels, 32, out minX, out minY, out maxX, out maxY)) return;
        int boxH = maxY - minY + 1;
        int bandTop = minY + (int)Math.Round(boxH * 0.62);
        int bandBottom = minY + (int)Math.Round(boxH * 0.90);
        if (bandBottom > maxY) bandBottom = maxY;
        if (bandTop >= bandBottom) return;
        for (int y = bandTop; y <= bandBottom; y++)
        {
            var buckets = new Dictionary<int, Bucket>();
            for (int x = minX; x <= maxX; x++)
            {
                int index = Index(pixels, x, y);
                if (pixels.Bytes[index + 3] < 160) continue;
                int key = QuantKey(pixels.Bytes[index + 2], pixels.Bytes[index + 1], pixels.Bytes[index]);
                Bucket bucket;
                if (!buckets.TryGetValue(key, out bucket))
                {
                    bucket = new Bucket();
                    buckets[key] = bucket;
                }
                bucket.Count++;
                bucket.Red += pixels.Bytes[index + 2];
                bucket.Green += pixels.Bytes[index + 1];
                bucket.Blue += pixels.Bytes[index];
            }
            if (buckets.Count == 0) continue;
            Bucket mode = null;
            foreach (Bucket bucket in buckets.Values)
                if (mode == null || bucket.Count > mode.Count) mode = bucket;
            byte red = (byte)(mode.Red / mode.Count);
            byte green = (byte)(mode.Green / mode.Count);
            byte blue = (byte)(mode.Blue / mode.Count);
            for (int x = minX; x <= maxX; x++)
            {
                int index = Index(pixels, x, y);
                if (pixels.Bytes[index + 3] < 160) continue;
                int distance = ColorDistance(pixels.Bytes[index + 2], pixels.Bytes[index + 1], pixels.Bytes[index], red, green, blue);
                if (distance < 36) continue;
                pixels.Bytes[index] = blue;
                pixels.Bytes[index + 1] = green;
                pixels.Bytes[index + 2] = red;
                pixels.Bytes[index + 3] = 255;
            }
        }
    }

    static void SeparateSymbol(Pixels pixels)
    {
        int minX;
        int minY;
        int maxX;
        int maxY;
        if (!OpaqueBox(pixels, 32, out minX, out minY, out maxX, out maxY)) return;
        int boxH = maxY - minY + 1;
        int bandTop = minY + (int)Math.Round(boxH * 0.60);
        int left = minX + Math.Max(1, (maxX - minX) / 8);
        int right = maxX - Math.Max(1, (maxX - minX) / 8);
        var buckets = new Dictionary<int, Bucket>();
        for (int y = minY; y < bandTop; y++)
        {
            for (int x = left; x <= right; x++)
            {
                int index = Index(pixels, x, y);
                if (pixels.Bytes[index + 3] < 200) continue;
                int key = QuantKey(pixels.Bytes[index + 2], pixels.Bytes[index + 1], pixels.Bytes[index]);
                Bucket bucket;
                if (!buckets.TryGetValue(key, out bucket))
                {
                    bucket = new Bucket();
                    buckets[key] = bucket;
                }
                bucket.Count++;
                bucket.Red += pixels.Bytes[index + 2];
                bucket.Green += pixels.Bytes[index + 1];
                bucket.Blue += pixels.Bytes[index];
            }
        }
        if (buckets.Count == 0) return;
        Bucket mode = null;
        foreach (Bucket bucket in buckets.Values)
            if (mode == null || bucket.Count > mode.Count) mode = bucket;
        double pageRed = mode.Red / (double)mode.Count;
        double pageGreen = mode.Green / (double)mode.Count;
        double pageBlue = mode.Blue / (double)mode.Count;
        for (int y = minY; y < bandTop; y++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                int index = Index(pixels, x, y);
                if (pixels.Bytes[index + 3] < 160) continue;
                double red = pixels.Bytes[index + 2];
                double green = pixels.Bytes[index + 1];
                double blue = pixels.Bytes[index];
                double distance = Math.Sqrt((red - pageRed) * (red - pageRed) + (green - pageGreen) * (green - pageGreen) + (blue - pageBlue) * (blue - pageBlue));
                double push = distance < 6 ? 0.0 : distance < 190 ? 2.15 : 1.0;
                if (Math.Abs(push - 1.0) < 0.01) continue;
                pixels.Bytes[index + 2] = ChannelByte(pageRed + (red - pageRed) * push);
                pixels.Bytes[index + 1] = ChannelByte(pageGreen + (green - pageGreen) * push);
                pixels.Bytes[index] = ChannelByte(pageBlue + (blue - pageBlue) * push);
            }
        }
    }

    static void HintSymbol(Pixels pixels)
    {
        int minX;
        int minY;
        int maxX;
        int maxY;
        if (!OpaqueBox(pixels, 32, out minX, out minY, out maxX, out maxY)) return;
        int bandTop = minY + (int)Math.Round((maxY - minY + 1) * 0.60);
        int left = minX + Math.Max(1, (maxX - minX) / 8);
        int right = maxX - Math.Max(1, (maxX - minX) / 8);
        var buckets = new Dictionary<int, Bucket>();
        for (int y = minY; y < bandTop; y++)
        {
            for (int x = left; x <= right; x++)
            {
                int index = Index(pixels, x, y);
                if (pixels.Bytes[index + 3] < 200) continue;
                int key = QuantKey(pixels.Bytes[index + 2], pixels.Bytes[index + 1], pixels.Bytes[index]);
                Bucket bucket;
                if (!buckets.TryGetValue(key, out bucket))
                {
                    bucket = new Bucket();
                    buckets[key] = bucket;
                }
                bucket.Count++;
                bucket.Red += pixels.Bytes[index + 2];
                bucket.Green += pixels.Bytes[index + 1];
                bucket.Blue += pixels.Bytes[index];
            }
        }
        if (buckets.Count == 0) return;
        Bucket mode = null;
        foreach (Bucket bucket in buckets.Values)
            if (mode == null || bucket.Count > mode.Count) mode = bucket;
        byte pageRed = (byte)(mode.Red / mode.Count);
        byte pageGreen = (byte)(mode.Green / mode.Count);
        byte pageBlue = (byte)(mode.Blue / mode.Count);
        var copy = (byte[])pixels.Bytes.Clone();
        for (int y = minY + 1; y < bandTop; y++)
        {
            for (int x = minX + 1; x < maxX; x++)
            {
                int index = Index(pixels, x, y);
                if (copy[index + 3] < 160) continue;
                if (ColorDistance(copy[index + 2], copy[index + 1], copy[index], pageRed, pageGreen, pageBlue) > 28) continue;
                int best = -1;
                byte bestRed = 0;
                byte bestGreen = 0;
                byte bestBlue = 0;
                for (int oy = -1; oy <= 1; oy++)
                {
                    for (int ox = -1; ox <= 1; ox++)
                    {
                        if (ox == 0 && oy == 0) continue;
                        int neighbor = Index(pixels, x + ox, y + oy);
                        if (copy[neighbor + 3] < 160) continue;
                        int distance = ColorDistance(copy[neighbor + 2], copy[neighbor + 1], copy[neighbor], pageRed, pageGreen, pageBlue);
                        if (distance > best)
                        {
                            best = distance;
                            bestRed = copy[neighbor + 2];
                            bestGreen = copy[neighbor + 1];
                            bestBlue = copy[neighbor];
                        }
                    }
                }
                if (best < 48) continue;
                pixels.Bytes[index + 2] = bestRed;
                pixels.Bytes[index + 1] = bestGreen;
                pixels.Bytes[index] = bestBlue;
            }
        }
    }

    static Bitmap DownsampleCrisp(Bitmap source, int canvas)
    {
        var frame = new Bitmap(canvas, canvas, PixelFormat.Format32bppArgb);
        var src = Read(source);
        var dst = Read(frame);
        Clear(dst);
        int scaleX = source.Width / canvas;
        int scaleY = source.Height / canvas;
        int coverCount = scaleX * scaleY;
        for (int y = 0; y < canvas; y++)
        {
            for (int x = 0; x < canvas; x++)
            {
                var buckets = new Dictionary<int, Bucket>();
                double alpha = 0;
                for (int oy = 0; oy < scaleY; oy++)
                {
                    for (int ox = 0; ox < scaleX; ox++)
                    {
                        int index = Index(src, x * scaleX + ox, y * scaleY + oy);
                        double pixelAlpha = src.Bytes[index + 3] / 255.0;
                        if (pixelAlpha <= 0) continue;
                        alpha += pixelAlpha;
                        int key = QuantKey(src.Bytes[index + 2], src.Bytes[index + 1], src.Bytes[index]);
                        Bucket bucket;
                        if (!buckets.TryGetValue(key, out bucket))
                        {
                            bucket = new Bucket();
                            buckets[key] = bucket;
                        }
                        bucket.Count++;
                        bucket.Red += src.Bytes[index + 2];
                        bucket.Green += src.Bytes[index + 1];
                        bucket.Blue += src.Bytes[index];
                    }
                }
                int destination = Index(dst, x, y);
                if (alpha < coverCount * 0.42 || buckets.Count == 0)
                {
                    dst.Bytes[destination] = 0;
                    dst.Bytes[destination + 1] = 0;
                    dst.Bytes[destination + 2] = 0;
                    dst.Bytes[destination + 3] = 0;
                    continue;
                }
                Bucket mode = null;
                foreach (Bucket bucket in buckets.Values)
                    if (mode == null || bucket.Count > mode.Count) mode = bucket;
                dst.Bytes[destination] = (byte)(mode.Blue / mode.Count);
                dst.Bytes[destination + 1] = (byte)(mode.Green / mode.Count);
                dst.Bytes[destination + 2] = (byte)(mode.Red / mode.Count);
                dst.Bytes[destination + 3] = 255;
            }
        }
        Write(frame, dst);
        return frame;
    }

    static void CleanBadgeSpecks(Bitmap bitmap)
    {
        var pixels = Read(bitmap);
        int minX;
        int minY;
        int maxX;
        int maxY;
        if (!OpaqueBox(pixels, 32, out minX, out minY, out maxX, out maxY)) return;
        int bandTop = minY + (int)Math.Round((maxY - minY + 1) * 0.68);
        for (int y = bandTop; y <= maxY; y++)
        {
            var luma = new List<int>();
            for (int x = minX; x <= maxX; x++)
            {
                int index = Index(pixels, x, y);
                if (pixels.Bytes[index + 3] < 200) continue;
                luma.Add(Luma(pixels.Bytes[index + 2], pixels.Bytes[index + 1], pixels.Bytes[index]));
            }
            if (luma.Count < 4) continue;
            luma.Sort();
            int median = luma[luma.Count / 2];
            for (int x = minX; x <= maxX; x++)
            {
                int index = Index(pixels, x, y);
                if (pixels.Bytes[index + 3] < 200) continue;
                int value = Luma(pixels.Bytes[index + 2], pixels.Bytes[index + 1], pixels.Bytes[index]);
                bool lightLetter = value > 230 && median < 190;
                bool darkLetter = value < 150 && median > 210;
                if (!lightLetter && !darkLetter) continue;
                int red = 0;
                int green = 0;
                int blue = 0;
                int count = 0;
                for (int neighbor = minX; neighbor <= maxX; neighbor++)
                {
                    int at = Index(pixels, neighbor, y);
                    if (pixels.Bytes[at + 3] < 200) continue;
                    int neighborLuma = Luma(pixels.Bytes[at + 2], pixels.Bytes[at + 1], pixels.Bytes[at]);
                    if (Math.Abs(neighborLuma - median) > 28) continue;
                    red += pixels.Bytes[at + 2];
                    green += pixels.Bytes[at + 1];
                    blue += pixels.Bytes[at];
                    count++;
                }
                if (count == 0) continue;
                pixels.Bytes[index + 2] = (byte)(red / count);
                pixels.Bytes[index + 1] = (byte)(green / count);
                pixels.Bytes[index] = (byte)(blue / count);
                pixels.Bytes[index + 3] = 255;
            }
        }
        Write(bitmap, pixels);
    }

    static int Luma(byte red, byte green, byte blue)
    {
        return (int)Math.Round(0.2126 * red + 0.7152 * green + 0.0722 * blue);
    }

    static void RepairSmall(Bitmap bitmap)
    {
        var pixels = Read(bitmap);
        var copy = (byte[])pixels.Bytes.Clone();
        for (int y = 1; y < pixels.Height - 1; y++)
        {
            for (int x = 1; x < pixels.Width - 1; x++)
            {
                int index = Index(pixels, x, y);
                int opaqueNeighbors = 0;
                int red = 0;
                int green = 0;
                int blue = 0;
                for (int oy = -1; oy <= 1; oy++)
                {
                    for (int ox = -1; ox <= 1; ox++)
                    {
                        if (ox == 0 && oy == 0) continue;
                        int neighbor = Index(pixels, x + ox, y + oy);
                        if (copy[neighbor + 3] == 0) continue;
                        opaqueNeighbors++;
                        blue += copy[neighbor];
                        green += copy[neighbor + 1];
                        red += copy[neighbor + 2];
                    }
                }
                if (copy[index + 3] == 0 && opaqueNeighbors >= 6)
                {
                    pixels.Bytes[index] = (byte)(blue / opaqueNeighbors);
                    pixels.Bytes[index + 1] = (byte)(green / opaqueNeighbors);
                    pixels.Bytes[index + 2] = (byte)(red / opaqueNeighbors);
                    pixels.Bytes[index + 3] = 255;
                }
                else if (copy[index + 3] != 0 && opaqueNeighbors <= 1)
                {
                    pixels.Bytes[index] = 0;
                    pixels.Bytes[index + 1] = 0;
                    pixels.Bytes[index + 2] = 0;
                    pixels.Bytes[index + 3] = 0;
                }
            }
        }
        Write(bitmap, pixels);
    }

    static bool OpaqueBox(Pixels pixels, int threshold, out int minX, out int minY, out int maxX, out int maxY)
    {
        minX = pixels.Width;
        minY = pixels.Height;
        maxX = -1;
        maxY = -1;
        for (int y = 0; y < pixels.Height; y++)
        {
            for (int x = 0; x < pixels.Width; x++)
            {
                if (pixels.Bytes[Index(pixels, x, y) + 3] < threshold) continue;
                if (x < minX) minX = x;
                if (y < minY) minY = y;
                if (x > maxX) maxX = x;
                if (y > maxY) maxY = y;
            }
        }
        return maxX >= 0;
    }

    static int QuantKey(byte red, byte green, byte blue)
    {
        return (QuantChannel(red) << 16) | (QuantChannel(green) << 8) | QuantChannel(blue);
    }

    static int QuantChannel(byte value)
    {
        int rounded = (value + 8) & ~15;
        return rounded > 255 ? 255 : rounded;
    }

    static int ColorDistance(byte r1, byte g1, byte b1, byte r2, byte g2, byte b2)
    {
        int dr = r1 - r2;
        int dg = g1 - g2;
        int db = b1 - b2;
        return (int)Math.Sqrt(dr * dr + dg * dg + db * db);
    }

    static byte ChannelByte(double value)
    {
        if (value <= 0) return 0;
        if (value >= 255) return 255;
        return (byte)Math.Round(value);
    }

    static void Clear(Pixels pixels)
    {
        Array.Clear(pixels.Bytes, 0, pixels.Bytes.Length);
    }

    static int Index(Pixels pixels, int x, int y)
    {
        return y * pixels.Stride + x * 4;
    }

    static Pixels Read(Bitmap bitmap)
    {
        var rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        var data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var bytes = new byte[data.Stride * bitmap.Height];
            Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
            return new Pixels(bitmap.Width, bitmap.Height, data.Stride, bytes);
        }
        finally { bitmap.UnlockBits(data); }
    }

    static void Write(Bitmap bitmap, Pixels pixels)
    {
        var rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        var data = bitmap.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try { Marshal.Copy(pixels.Bytes, 0, data.Scan0, pixels.Stride * bitmap.Height); }
        finally { bitmap.UnlockBits(data); }
    }

    sealed class Bucket
    {
        internal int Count;
        internal int Red;
        internal int Green;
        internal int Blue;
    }

    sealed class Pixels
    {
        internal readonly int Width;
        internal readonly int Height;
        internal readonly int Stride;
        internal readonly byte[] Bytes;
        internal Pixels(int width, int height, int stride, byte[] bytes)
        {
            Width = width;
            Height = height;
            Stride = stride;
            Bytes = bytes;
        }
    }
}
