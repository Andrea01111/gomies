package com.gomies.clips;

import android.media.Image;
import android.media.MediaCodec;
import android.media.MediaCodecInfo;
import android.media.MediaFormat;
import android.media.MediaMuxer;
import android.util.Log;

import java.nio.ByteBuffer;

/**
 * Encodeur MP4 H.264 (MediaCodec + MediaMuxer) pour les clips Gomies.
 * Entrée : images I420 (Y, U, V séparés) écrites dans les plans de l'Image d'entrée du codec,
 * en respectant rowStride / pixelStride (gère I420 comme NV12 / NV21 selon l'appareil).
 * Utilisé depuis AndroidMp4Encoder.cs : start(), addFrame() x N, finish() (libère toujours).
 */
public final class GomiesMp4Encoder {
    static final String TAG = "GomiesClips";
    static final long TIMEOUT_US = 10000;

    private final String path;
    private final int width, height, fps, bitrate;
    private MediaCodec codec;
    private MediaMuxer muxer;
    private int track = -1;
    private boolean muxing;
    private int samples;
    private long lastPts;
    private final MediaCodec.BufferInfo info = new MediaCodec.BufferInfo();

    public GomiesMp4Encoder(String path, int width, int height, int fps, int bitrate) {
        this.path = path; this.width = width; this.height = height; this.fps = fps; this.bitrate = bitrate;
    }

    public boolean start() {
        try {
            MediaFormat f = MediaFormat.createVideoFormat(MediaFormat.MIMETYPE_VIDEO_AVC, width, height);
            f.setInteger(MediaFormat.KEY_COLOR_FORMAT, MediaCodecInfo.CodecCapabilities.COLOR_FormatYUV420Flexible);
            f.setInteger(MediaFormat.KEY_BIT_RATE, bitrate);
            f.setInteger(MediaFormat.KEY_FRAME_RATE, fps);
            f.setInteger(MediaFormat.KEY_I_FRAME_INTERVAL, 1);
            codec = MediaCodec.createEncoderByType(MediaFormat.MIMETYPE_VIDEO_AVC);
            codec.configure(f, null, null, MediaCodec.CONFIGURE_FLAG_ENCODE);
            codec.start();
            muxer = new MediaMuxer(path, MediaMuxer.OutputFormat.MUXER_OUTPUT_MPEG_4);
            return true;
        } catch (Exception e) {
            Log.e(TAG, "start", e);
            release();
            return false;
        }
    }

    public boolean addFrame(byte[] y, byte[] u, byte[] v, long ptsUs) {
        if (codec == null) return false;
        try {
            int idx = -1;
            for (int tries = 0; tries < 200 && idx < 0; tries++) {
                idx = codec.dequeueInputBuffer(TIMEOUT_US);
                if (idx < 0) drain(false);
            }
            if (idx < 0) { Log.w(TAG, "pas de tampon d'entrée"); return false; }
            Image img = codec.getInputImage(idx);
            int size = width * height * 3 / 2;
            if (img != null) {
                Image.Plane[] planes = img.getPlanes();
                writePlane(planes[0], y, width, height);
                writePlane(planes[1], u, width / 2, height / 2);
                writePlane(planes[2], v, width / 2, height / 2);
            } else {
                ByteBuffer buf = codec.getInputBuffer(idx);
                buf.clear();
                buf.put(y, 0, width * height);
                int cs = (width / 2) * (height / 2);
                buf.put(u, 0, cs);
                buf.put(v, 0, cs);
            }
            codec.queueInputBuffer(idx, 0, size, ptsUs, 0);
            lastPts = ptsUs;
            drain(false);
            return true;
        } catch (Exception e) {
            Log.e(TAG, "addFrame", e);
            return false;
        }
    }

    private static void writePlane(Image.Plane plane, byte[] src, int w, int h) {
        ByteBuffer buf = plane.getBuffer();
        int rowStride = plane.getRowStride(), pixelStride = plane.getPixelStride();
        if (pixelStride == 1 && rowStride == w) {
            buf.position(0);
            buf.put(src, 0, w * h);
            return;
        }
        for (int row = 0; row < h; row++) {
            int base = row * rowStride;
            if (pixelStride == 1) {
                buf.position(base);
                buf.put(src, row * w, w);
            } else {
                for (int x = 0; x < w; x++) buf.put(base + x * pixelStride, src[row * w + x]);
            }
        }
    }

    /** Vide la sortie du codec dans le muxer. eos = attendre la fin du flux. */
    private boolean drain(boolean eos) {
        int idle = 0;
        while (true) {
            int out = codec.dequeueOutputBuffer(info, eos ? TIMEOUT_US : 0);
            if (out == MediaCodec.INFO_TRY_AGAIN_LATER) {
                if (!eos || ++idle > 300) return false;
            } else if (out == MediaCodec.INFO_OUTPUT_FORMAT_CHANGED) {
                if (muxing) continue;
                track = muxer.addTrack(codec.getOutputFormat());
                muxer.start();
                muxing = true;
            } else if (out >= 0) {
                idle = 0;
                ByteBuffer data = codec.getOutputBuffer(out);
                if ((info.flags & MediaCodec.BUFFER_FLAG_CODEC_CONFIG) != 0) info.size = 0;
                if (info.size > 0 && muxing && data != null) {
                    data.position(info.offset);
                    data.limit(info.offset + info.size);
                    muxer.writeSampleData(track, data, info);
                    samples++;
                }
                codec.releaseOutputBuffer(out, false);
                if ((info.flags & MediaCodec.BUFFER_FLAG_END_OF_STREAM) != 0) return true;
            }
        }
    }

    /** Termine le fichier et libère tout. true si au moins une image a été écrite. */
    public boolean finish() {
        boolean ok = false;
        try {
            if (codec != null) {
                int idx = codec.dequeueInputBuffer(100000);
                if (idx >= 0) codec.queueInputBuffer(idx, 0, 0, lastPts + 1000000L / Math.max(1, fps), MediaCodec.BUFFER_FLAG_END_OF_STREAM);
                drain(true);
                ok = samples > 0;
            }
        } catch (Exception e) {
            Log.e(TAG, "finish", e);
        } finally {
            release();
        }
        return ok;
    }

    private void release() {
        try { if (codec != null) { codec.stop(); } } catch (Exception ignored) {}
        try { if (codec != null) { codec.release(); } } catch (Exception ignored) {}
        codec = null;
        try { if (muxer != null && muxing && samples > 0) muxer.stop(); } catch (Exception e) { Log.e(TAG, "muxer.stop", e); }
        try { if (muxer != null) muxer.release(); } catch (Exception ignored) {}
        muxer = null;
        muxing = false;
    }
}
