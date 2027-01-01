package app.ostrovok.remote;

import android.content.ContentProvider;
import android.content.ContentValues;
import android.database.Cursor;
import android.database.MatrixCursor;
import android.net.Uri;
import android.os.ParcelFileDescriptor;
import android.provider.OpenableColumns;
import java.io.File;
import java.io.FileNotFoundException;
import java.util.List;

/** Отдаёт другим программам только те скачанные с компьютера файлы, которые человек сам решил открыть или отправить. */
public class Files extends ContentProvider {
    static File dir(android.content.Context c) { return new File(c.getCacheDir(), "pc"); }
    static Uri uri(File f, String type) { return new Uri.Builder().scheme("content").authority("app.ostrovok.remote.files").appendPath(f.getParentFile().getName()).appendPath(f.getName()).appendQueryParameter("t", type).build(); }

    private File file(Uri u) throws FileNotFoundException {
        List<String> p = u.getPathSegments();
        if (p.size() != 2 || p.get(0).contains("..") || p.get(0).contains("/") || p.get(1).equals("..") || p.get(1).contains("/")) throw new FileNotFoundException();
        File f = new File(new File(dir(getContext()), p.get(0)), p.get(1));
        if (!f.isFile()) throw new FileNotFoundException();
        return f;
    }
    @Override public boolean onCreate() { return true; }
    @Override public String getType(Uri u) { String t = u.getQueryParameter("t"); return t == null || t.isEmpty() ? "application/octet-stream" : t; }
    @Override public ParcelFileDescriptor openFile(Uri u, String mode) throws FileNotFoundException { return ParcelFileDescriptor.open(file(u), ParcelFileDescriptor.MODE_READ_ONLY); }
    @Override public Cursor query(Uri u, String[] want, String s, String[] a, String o) {
        try {
            File f = file(u);
            String[] cols = want != null ? want : new String[] { OpenableColumns.DISPLAY_NAME, OpenableColumns.SIZE };
            Object[] row = new Object[cols.length];
            for (int i = 0; i < cols.length; i++) row[i] = OpenableColumns.DISPLAY_NAME.equals(cols[i]) ? f.getName() : OpenableColumns.SIZE.equals(cols[i]) ? (Object) f.length() : null;
            MatrixCursor c = new MatrixCursor(cols, 1);
            c.addRow(row);
            return c;
        } catch (FileNotFoundException e) { return null; }
    }
    @Override public Uri insert(Uri u, ContentValues v) { throw new UnsupportedOperationException(); }
    @Override public int delete(Uri u, String s, String[] a) { throw new UnsupportedOperationException(); }
    @Override public int update(Uri u, ContentValues v, String s, String[] a) { throw new UnsupportedOperationException(); }
}
