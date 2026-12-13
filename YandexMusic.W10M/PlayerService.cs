using System;
using Windows.Media;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Media.Control;

namespace YandexMusic.W10M
{
    // MediaPlayer is available on the project's minimum UWP platform (15063).
    // BackgroundCapableMedia plus SMTC allows system-level transport controls.
    public sealed class PlayerService : IDisposable
    {
        private readonly MediaPlayer _player;
        private readonly SystemMediaTransportControls _controls;

        public event EventHandler<string> StatusChanged;
        public event EventHandler<string> PlaybackError;

        public PlayerService()
        {
            _player = new MediaPlayer();
            _player.AudioCategory = MediaPlayerAudioCategory.BackgroundCapableMedia;
            _player.CommandManager.IsEnabled = true;

            _controls = _player.SystemMediaTransportControls;
            _controls.IsEnabled = true;
            _controls.IsPlayEnabled = true;
            _controls.IsPauseEnabled = true;
            _controls.IsStopEnabled = true;
            _controls.ButtonPressed += Controls_ButtonPressed;

            _player.MediaFailed += Player_MediaFailed;
            _player.MediaEnded += Player_MediaEnded;
            _player.PlaybackSession.PlaybackStateChanged += PlaybackSession_PlaybackStateChanged;
        }

        public void Play(string streamUrl, string title, string artist)
        {
            if (String.IsNullOrWhiteSpace(streamUrl))
                throw new ArgumentException("Ссылка на аудиопоток пуста.", "streamUrl");

            _controls.DisplayUpdater.Type = MediaPlaybackType.Music;
            _controls.DisplayUpdater.MusicProperties.Title = title ?? String.Empty;
            _controls.DisplayUpdater.MusicProperties.Artist = artist ?? String.Empty;
            _controls.DisplayUpdater.Update();

            _player.Source = MediaSource.CreateFromUri(new Uri(streamUrl));
            _player.Play();
            _controls.PlaybackStatus = MediaPlaybackStatus.Playing;
        }

        public void Toggle()
        {
            var state = _player.PlaybackSession.PlaybackState;
            if (state == MediaPlaybackState.Playing)
            {
                _player.Pause();
                _controls.PlaybackStatus = MediaPlaybackStatus.Paused;
            }
            else if (state == MediaPlaybackState.Paused ||
                     state == MediaPlaybackState.None)
            {
                _player.Play();
                _controls.PlaybackStatus = MediaPlaybackStatus.Playing;
            }
        }

        public void Stop()
        {
            _player.Pause();
            _player.Source = null;
            _controls.PlaybackStatus = MediaPlaybackStatus.Stopped;
        }

        private void Controls_ButtonPressed(
            SystemMediaTransportControls sender,
            SystemMediaTransportControlsButtonPressedEventArgs args)
        {
            switch (args.Button)
            {
                case SystemMediaTransportControlsButton.Play:
                    _player.Play();
                    break;
                case SystemMediaTransportControlsButton.Pause:
                    _player.Pause();
                    break;
                case SystemMediaTransportControlsButton.Stop:
                    Stop();
                    break;
            }
        }

        private void PlaybackSession_PlaybackStateChanged(
            MediaPlaybackSession sender, object args)
        {
            var state = sender.PlaybackState;
            if (state == MediaPlaybackState.Playing)
            {
                _controls.PlaybackStatus = MediaPlaybackStatus.Playing;
                RaiseStatus("Воспроизведение");
            }
            else if (state == MediaPlaybackState.Paused)
            {
                _controls.PlaybackStatus = MediaPlaybackStatus.Paused;
                RaiseStatus("Пауза");
            }
            else if (state == MediaPlaybackState.Buffering ||
                     state == MediaPlaybackState.Opening)
            {
                RaiseStatus("Загрузка аудио…");
            }
        }

        private void Player_MediaEnded(MediaPlayer sender, object args)
        {
            _controls.PlaybackStatus = MediaPlaybackStatus.Stopped;
            RaiseStatus("Трек завершён");
        }

        private void Player_MediaFailed(MediaPlayer sender, MediaPlayerFailedEventArgs args)
        {
            _controls.PlaybackStatus = MediaPlaybackStatus.Closed;
            var message = String.IsNullOrWhiteSpace(args.ErrorMessage)
                ? "Не удалось открыть аудиопоток."
                : args.ErrorMessage;
            var handler = PlaybackError;
            if (handler != null) handler(this, message);
        }

        private void RaiseStatus(string message)
        {
            var handler = StatusChanged;
            if (handler != null) handler(this, message);
        }

        public void Dispose()
        {
            _controls.ButtonPressed -= Controls_ButtonPressed;
            _player.MediaFailed -= Player_MediaFailed;
            _player.MediaEnded -= Player_MediaEnded;
            _player.PlaybackSession.PlaybackStateChanged -= PlaybackSession_PlaybackStateChanged;
            _player.Dispose();
        }
    }
}
