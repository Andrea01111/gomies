package com.gomies.clips;

import android.app.Activity;
import android.content.ClipData;
import android.content.Context;
import android.content.Intent;
import android.net.Uri;
import android.util.Log;

import java.io.File;

/** Feuille de partage Android pour les clips Gomies (appelée depuis AndroidShareSheet.cs). */
public final class GomiesShare {
    static final String TAG = "GomiesClips";

    private GomiesShare() {}

    /** Dossier des clips, servi par GomiesClipProvider (cache interne, pas de permission de stockage). */
    public static String clipDir(Context ctx) {
        File dir = new File(ctx.getCacheDir(), "gomies_clips");
        if (!dir.exists() && !dir.mkdirs()) Log.w(TAG, "mkdirs " + dir);
        return dir.getAbsolutePath();
    }

    /** Ouvre le sélecteur d'applis. path vide = texte seul. Renvoie false si rien n'a pu être lancé. */
    public static boolean share(final Activity activity, String path, String mime, String title, String text) {
        try {
            Intent send = new Intent(Intent.ACTION_SEND);
            if (path != null && path.length() > 0) {
                File file = new File(path);
                if (!file.isFile()) { Log.w(TAG, "fichier absent " + path); return false; }
                Uri uri = GomiesClipProvider.uriFor(activity, file);
                send.setType(mime != null && mime.length() > 0 ? mime : GomiesClipProvider.mimeOf(file.getName()));
                send.putExtra(Intent.EXTRA_STREAM, uri);
                send.setClipData(ClipData.newRawUri("", uri));
                send.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
            } else {
                send.setType("text/plain");
            }
            if (text != null && text.length() > 0) send.putExtra(Intent.EXTRA_TEXT, text);
            final Intent chooser = Intent.createChooser(send, title);
            chooser.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
            activity.runOnUiThread(new Runnable() {
                @Override public void run() {
                    try { activity.startActivity(chooser); } catch (Exception e) { Log.e(TAG, "startActivity", e); }
                }
            });
            return true;
        } catch (Exception e) {
            Log.e(TAG, "share", e);
            return false;
        }
    }
}
