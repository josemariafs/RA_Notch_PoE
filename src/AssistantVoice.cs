using System;
using System.Globalization;
using System.Speech.Recognition;
using System.Speech.Synthesis;
using System.Text;
using System.Windows.Forms;

namespace Gili
{
    /// <summary>
    /// Hands-free mode for the assistant: the installed Windows recognizer turns speech into
    /// a question, and the Spanish SAPI voice reads the answer back. Everything stays local.
    /// </summary>
    partial class IslandForm
    {
        SpeechRecognitionEngine aiRecognizer;
        SpeechSynthesizer aiSpeech;
        Timer aiVoiceTimer;
        bool aiVoiceLoaded, aiVoice, aiListening, aiSpeaking, aiVoiceReady, aiVoiceFailed;
        string aiVoiceNote = "";

        bool AiVoice
        {
            get
            {
                if (!aiVoiceLoaded) { aiVoice = settings.GetBool("ai.voice", false); aiVoiceLoaded = true; }
                return aiVoice;
            }
        }

        bool AiPageVisible
        {
            get { return expanded && (FullScreenSize || page == AssistantPage); }
        }

        void ToggleAiVoice()
        {
            aiVoice = !AiVoice;
            aiVoiceLoaded = true;
            aiVoiceNote = "";
            aiVoiceFailed = false;
            settings.Set("ai.voice", aiVoice);
            settings.Save();
            if (aiVoice) StartVoiceListening();
            else StopVoiceSession();
            Kick();
        }

        /// <summary>Starts or stops the microphone as the AI tab is opened, switched away or closed.</summary>
        void SyncVoice()
        {
            if (!AiVoice || !AiPageVisible) { StopVoiceSession(); return; }
            if (aiBusy || aiSpeaking) return; // the answer handler resumes listening
            StartVoiceListening();
        }

        void EnsureVoice()
        {
            if (aiVoiceReady) return;
            RecognizerInfo info = null;
            foreach (var candidate in SpeechRecognitionEngine.InstalledRecognizers())
            {
                if (candidate.Culture.Name.StartsWith("es", StringComparison.OrdinalIgnoreCase)) { info = candidate; break; }
            }
            aiRecognizer = info != null ? new SpeechRecognitionEngine(info) : new SpeechRecognitionEngine();
            string testWav = Environment.GetEnvironmentVariable("NOTCH_VOICE_WAV");
            if (!string.IsNullOrEmpty(testWav) && System.IO.File.Exists(testWav))
                aiRecognizer.SetInputToWaveFile(testWav); // development aid
            else
                aiRecognizer.SetInputToDefaultAudioDevice();
            aiRecognizer.LoadGrammar(new DictationGrammar());
            aiRecognizer.InitialSilenceTimeout = TimeSpan.FromSeconds(8);
            aiRecognizer.BabbleTimeout = TimeSpan.FromSeconds(5);
            aiRecognizer.EndSilenceTimeout = TimeSpan.FromMilliseconds(650);
            aiRecognizer.EndSilenceTimeoutAmbiguous = TimeSpan.FromMilliseconds(950);
            aiRecognizer.RecognizeCompleted += OnVoiceCompleted;

            aiSpeech = new SpeechSynthesizer();
            try { aiSpeech.SelectVoiceByHints(VoiceGender.NotSet, VoiceAge.NotSet, 0, new CultureInfo("es-ES")); }
            catch (Exception) { }
            aiSpeech.Rate = 1;
            aiSpeech.SpeakCompleted += OnVoiceSpoken;

            aiVoiceTimer = new Timer();
            aiVoiceTimer.Interval = 650;
            aiVoiceTimer.Tick += delegate
            {
                aiVoiceTimer.Stop();
                if (AiVoice && AiPageVisible && !aiBusy && !aiSpeaking) StartVoiceListening();
            };
            aiVoiceReady = true;
        }

        void StartVoiceListening()
        {
            if (!AiVoice || !AiPageVisible || aiBusy || aiSpeaking || aiListening) return;
            try
            {
                EnsureVoice();
                aiVoiceNote = "";
                aiVoiceFailed = false;
                aiListening = true;
                aiRecognizer.RecognizeAsync(RecognizeMode.Single);
                Kick();
            }
            catch (Exception ex)
            {
                VoiceFailed("No puedo usar el micrófono. Revisa Privacidad > Micrófono.");
                Log.Write("ai voice: " + ex.Message);
            }
        }

        void OnVoiceCompleted(object sender, RecognizeCompletedEventArgs e)
        {
            string text = null;
            float confidence = 0f;
            bool cancelled = e.Cancelled;
            bool failed = e.Error != null;
            if (e.Result != null) { text = e.Result.Text; confidence = e.Result.Confidence; }
            Post(delegate { VoiceCompleted(text, confidence, cancelled, failed); });
        }

        void VoiceCompleted(string text, float confidence, bool cancelled, bool failed)
        {
            aiListening = false;
            if (!AiVoice || !AiPageVisible) { Kick(); return; }
            if (failed) { VoiceFailed("No puedo escuchar. Revisa el micrófono."); return; }
            if (cancelled) { Kick(); return; }
            text = (text ?? "").Trim();
            if (text.Length < 2 || confidence < 0.35f)
            {
                ScheduleListening();
                Kick();
                return;
            }

            if (aiInputActive)
            {
                // Dictation into the open field: do not send it behind the user's back.
                if (aiInput.Length > 0 && !char.IsWhiteSpace(aiInput[aiInput.Length - 1])) InsertAiText(" ");
                InsertAiText(text);
                aiVoiceNote = "Dictado listo: revisa y pulsa Enviar";
                aiVoiceFailed = false;
            }
            else
            {
                aiInput = text;
                aiCaret = text.Length;
                SendAssistant();
                return;
            }
            Kick();
        }

        void ScheduleListening()
        {
            if (!AiVoice || !AiPageVisible || aiBusy || aiSpeaking || aiVoiceTimer == null) return;
            aiVoiceTimer.Interval = 650;
            aiVoiceTimer.Stop();
            aiVoiceTimer.Start();
        }

        void SpeakAnswer(string answer)
        {
            if (!AiVoice || !AiPageVisible) { ScheduleListening(); return; }
            string text = Spoken(answer);
            if (text.Length == 0) { ScheduleListening(); return; }
            try
            {
                EnsureVoice();
                aiSpeech.SpeakAsyncCancelAll();
                aiListening = false;
                aiSpeaking = true;
                aiVoiceNote = "";
                Kick();
                aiSpeech.SpeakAsync(text);
            }
            catch (Exception ex)
            {
                aiSpeaking = false;
                aiVoiceNote = "No puedo reproducir la respuesta en voz alta.";
                Log.Write("ai voice: " + ex.Message);
                Kick();
            }
        }

        void OnVoiceSpoken(object sender, SpeakCompletedEventArgs e)
        {
            Post(delegate
            {
                aiSpeaking = false;
                if (AiVoice && AiPageVisible && !aiBusy) ScheduleListening();
                Kick();
            });
        }

        void StopVoiceSession()
        {
            aiVoiceNote = "";
            aiVoiceFailed = false;
            if (aiListening && aiRecognizer != null)
            {
                try { aiRecognizer.RecognizeAsyncCancel(); } catch (Exception) { }
            }
            if (aiSpeech != null)
            {
                try { aiSpeech.SpeakAsyncCancelAll(); } catch (Exception) { }
            }
            aiListening = false;
            aiSpeaking = false;
            if (aiVoiceTimer != null) aiVoiceTimer.Stop();
        }

        void VoiceFailed(string message)
        {
            aiVoiceNote = message;
            aiVoiceFailed = true;
            aiVoice = false;
            aiVoiceLoaded = true;
            aiListening = false;
            aiSpeaking = false;
            settings.Set("ai.voice", false);
            settings.Save();
            if (aiVoiceTimer != null) aiVoiceTimer.Stop();
            Kick();
        }

        void DisposeVoice()
        {
            try
            {
                if (aiRecognizer != null) { aiRecognizer.RecognizeAsyncCancel(); aiRecognizer.Dispose(); aiRecognizer = null; }
            }
            catch (Exception) { }
            try
            {
                if (aiSpeech != null) { aiSpeech.SpeakAsyncCancelAll(); aiSpeech.Dispose(); aiSpeech = null; }
            }
            catch (Exception) { }
            try { if (aiVoiceTimer != null) { aiVoiceTimer.Dispose(); aiVoiceTimer = null; } } catch (Exception) { }
        }

        /// <summary>Plain text for SAPI: no markdown, capped to something reasonable to listen to.</summary>
        static string Spoken(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string clean = text.Replace("**", "").Replace("`", "").Replace("#", "").Replace("\r", "");
            if (clean.Length > 700)
            {
                int cut = clean.LastIndexOfAny(new[] { '.', '!', '?', '\n' }, 700);
                clean = cut > 200 ? clean.Substring(0, cut + 1) : clean.Substring(0, 700);
            }
            return clean.Trim();
        }
    }
}
