package io.myphone.sound;

import android.media.AudioAttributes;
import android.media.AudioFormat;
import android.media.AudioTrack;
import android.os.Process;
import java.io.BufferedReader;
import java.io.EOFException;
import java.io.InputStreamReader;
import java.nio.charset.StandardCharsets;
import java.util.Base64;

public final class Speaker {
    public static void main(String[] args) {
        try {
            play(args);
            System.exit(0);
        } catch (Exception e) {
            e.printStackTrace();
            System.exit(1);
        }
    }
    private static void play(String[] args) throws Exception {
        int rate = Integer.parseInt(args[0]);
        int ms = Integer.parseInt(args[1]);
        Process.setThreadPriority(Process.THREAD_PRIORITY_AUDIO);
        int min = AudioTrack.getMinBufferSize(rate, AudioFormat.CHANNEL_OUT_STEREO, AudioFormat.ENCODING_PCM_16BIT);
        if (min <= 0) throw new IllegalArgumentException("Unsupported sample rate: " + rate);
        AudioTrack player = new AudioTrack.Builder()
            .setAudioAttributes(new AudioAttributes.Builder()
                .setUsage(AudioAttributes.USAGE_MEDIA).setContentType(AudioAttributes.CONTENT_TYPE_MUSIC).build())
            .setAudioFormat(new AudioFormat.Builder().setSampleRate(rate)
                .setChannelMask(AudioFormat.CHANNEL_OUT_STEREO).setEncoding(AudioFormat.ENCODING_PCM_16BIT).build())
            .setBufferSizeInBytes(Math.max(min, rate * ms / 1000 * 4))
            .setTransferMode(AudioTrack.MODE_STREAM).build();
        try {
            BufferedReader in = new BufferedReader(new InputStreamReader(System.in, StandardCharsets.US_ASCII), 8192);
            // Windows .NET Framework may prefix redirected stdin with a console encoding BOM.
            String header = in.readLine();
            if (header == null || !header.endsWith("MPS2")) throw new java.io.IOException("Bad speaker stream header");
            Base64.Decoder decoder = Base64.getDecoder();
            player.play();
            System.out.println("READY " + player.getBufferSizeInFrames());
            long total = 0;
            while (true) {
                String line = in.readLine();
                if (line == null) throw new EOFException("Audio stream disconnected");
                if (line.isEmpty()) break;
                byte[] bytes = decoder.decode(line);
                int count = bytes.length;
                if (count == 0 || count > 65536 || count % 4 != 0) throw new IllegalArgumentException("Bad packet");
                int offset = 0;
                while (offset < count) {
                    int written = player.write(bytes, offset, count - offset, AudioTrack.WRITE_BLOCKING);
                    if (written <= 0) throw new IllegalStateException("AudioTrack.write: " + written);
                    offset += written;
                }
                total += count / 4;
                System.out.println("ACK " + total + " " + (player.getPlaybackHeadPosition() & 0xffffffffL) + " " + player.getUnderrunCount());
            }
        } finally {
            player.pause();
            player.flush();
            player.release();
        }
    }
}
