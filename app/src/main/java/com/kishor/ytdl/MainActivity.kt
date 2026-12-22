package com.kishor.ytdl

import android.app.Activity
import android.content.ContentValues
import android.content.Intent
import android.os.Bundle
import android.os.Environment
import android.provider.MediaStore
import android.view.WindowManager
import android.widget.*
import com.yausername.ffmpeg.FFmpeg
import com.yausername.youtubedl_android.YoutubeDL
import com.yausername.youtubedl_android.YoutubeDLRequest
import java.io.File
import kotlin.concurrent.thread

class MainActivity : Activity() {
    override fun onCreate(state: Bundle?) {
        super.onCreate(state)
        val url = EditText(this).apply { hint = "Video URL" }
        val quality = Spinner(this).apply {
            adapter = ArrayAdapter(context, android.R.layout.simple_spinner_dropdown_item,
                listOf("Best MP4", "720p MP4", "MP3 audio"))
        }
        val button = Button(this).apply { text = "Download" }
        val status = TextView(this)
        setContentView(LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            fitsSystemWindows = true
            setPadding(48, 48, 48, 48)
            listOf(url, quality, button, status).forEach { addView(it) }
        })
        if (intent.action == Intent.ACTION_SEND) url.setText(intent.getStringExtra(Intent.EXTRA_TEXT))

        fun show(s: String) = runOnUiThread { status.text = s }

        button.setOnClickListener {
            val link = url.text.toString().trim()
            if (!link.startsWith("http")) { show("Enter a valid link"); return@setOnClickListener }
            val choice = quality.selectedItemPosition
            button.isEnabled = false
            window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
            thread {
                val dir = File(cacheDir, "dl").apply { deleteRecursively(); mkdirs() }
                try {
                    show("Preparing…")
                    YoutubeDL.getInstance().init(applicationContext)
                    FFmpeg.getInstance().init(applicationContext)
                    runCatching { YoutubeDL.getInstance().updateYoutubeDL(applicationContext) }
                    val request = YoutubeDLRequest(link)
                    request.addOption("--no-playlist")
                    request.addOption("-o", "${dir.absolutePath}/%(title).100B.%(ext)s")
                    if (choice == 2) {
                        request.addOption("-x")
                        request.addOption("--audio-format", "mp3")
                    } else {
                        request.addOption("-S", if (choice == 1) "res:720,ext:mp4:m4a" else "res,ext:mp4:m4a")
                        request.addOption("--merge-output-format", "mp4")
                    }
                    YoutubeDL.getInstance().execute(request) { p, _, _ -> show("Downloading ${p.coerceAtLeast(0f).toInt()}%") }
                    val files = dir.listFiles().orEmpty()
                    check(files.isNotEmpty()) { "No file produced" }
                    files.forEach { save(it) }
                    show("Saved to Download/YTDownloader")
                } catch (e: Exception) {
                    show("Failed: ${e.message}")
                } finally {
                    dir.deleteRecursively()
                    runOnUiThread {
                        button.isEnabled = true
                        window.clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
                    }
                }
            }
        }
    }

    private fun save(file: File) {
        val values = ContentValues().apply {
            put(MediaStore.Downloads.DISPLAY_NAME, file.name)
            put(MediaStore.Downloads.RELATIVE_PATH, "${Environment.DIRECTORY_DOWNLOADS}/YTDownloader")
        }
        val uri = contentResolver.insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, values) ?: error("Cannot save")
        contentResolver.openOutputStream(uri)!!.use { out -> file.inputStream().use { it.copyTo(out) } }
    }
}
