package com.gomies.clips;

import android.content.ContentProvider;
import android.content.ContentValues;
import android.content.Context;
import android.database.Cursor;
import android.database.MatrixCursor;
import android.net.Uri;
import android.os.ParcelFileDescriptor;
import android.provider.OpenableColumns;

import java.io.File;
import java.io.FileNotFoundException;

/**
 * ContentProvider minimal (sans androidx) qui sert en LECTURE SEULE les fichiers du dossier des clips.
 * Déclaré au build par ClipsAndroidManifest.cs : authority = <package>.gomiesclips, exported=false,
 * grantUriPermissions=true (l'appli choisie reçoit un droit de lecture temporaire sur l'URI partagée).
 */
public final class GomiesClipProvider extends ContentProvider {
    static final String SUFFIX = ".gomiesclips";

    static Uri uriFor(Context ctx, File file) {
        return new Uri.Builder().scheme("content").authority(ctx.getPackageName() + SUFFIX).appendPath(file.getName()).build();
    }

    static String mimeOf(String name) {
        String n = name.toLowerCase();
        if (n.endsWith(".mp4")) return "video/mp4";
        if (n.endsWith(".gif")) return "image/gif";
        if (n.endsWith(".png")) return "image/png";
        return "application/octet-stream";
    }

    private File fileFor(Uri uri) throws FileNotFoundException {
        String seg = uri.getLastPathSegment();
        if (seg == null) throw new FileNotFoundException("uri " + uri);
        // nom seul : aucune remontée de dossier possible
        File f = new File(GomiesShare.clipDir(getContext()), new File(seg).getName());
        if (!f.isFile()) throw new FileNotFoundException(f.getAbsolutePath());
        return f;
    }

    @Override public boolean onCreate() { return true; }

    @Override public String getType(Uri uri) { return mimeOf(String.valueOf(uri.getLastPathSegment())); }

    @Override public ParcelFileDescriptor openFile(Uri uri, String mode) throws FileNotFoundException {
        if (mode == null || !mode.startsWith("r") || mode.contains("w")) throw new SecurityException("lecture seule");
        return ParcelFileDescriptor.open(fileFor(uri), ParcelFileDescriptor.MODE_READ_ONLY);
    }

    @Override public Cursor query(Uri uri, String[] projection, String selection, String[] args, String sort) {
        File f;
        try { f = fileFor(uri); } catch (FileNotFoundException e) { return null; }
        String[] cols = projection != null ? projection : new String[] { OpenableColumns.DISPLAY_NAME, OpenableColumns.SIZE };
        MatrixCursor c = new MatrixCursor(cols, 1);
        Object[] row = new Object[cols.length];
        for (int i = 0; i < cols.length; i++) {
            if (OpenableColumns.DISPLAY_NAME.equals(cols[i])) row[i] = f.getName();
            else if (OpenableColumns.SIZE.equals(cols[i])) row[i] = f.length();
        }
        c.addRow(row);
        return c;
    }

    @Override public Uri insert(Uri uri, ContentValues values) { return null; }
    @Override public int delete(Uri uri, String selection, String[] args) { return 0; }
    @Override public int update(Uri uri, ContentValues values, String selection, String[] args) { return 0; }
}
