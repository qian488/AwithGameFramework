mergeInto(LibraryManager.library, {
    M098LoadProgress: function (version, round, completed) {
        try {
            var value = window.localStorage.getItem('awith.test.m098.progress');
            if (value === null) return 0;
            var progress = JSON.parse(value);
            if (!progress || !Number.isInteger(progress.version) || !Number.isInteger(progress.round) ||
                typeof progress.completed !== 'boolean') return -1;
            HEAP32[version >> 2] = progress.version;
            HEAP32[round >> 2] = progress.round;
            HEAP32[completed >> 2] = progress.completed ? 1 : 0;
            return 1;
        } catch (error) {
            return -1;
        }
    },

    M098SaveProgress: function (version, round, completed) {
        try {
            var storage = window.localStorage;
            var key = 'awith.test.m098.progress';
            var previous = JSON.parse(storage.getItem(key));
            if (previous && previous.version > version) return 0;
            if (previous && previous.version === version) {
                round = Math.max(round, previous.round);
                completed = completed || previous.completed;
            }
            storage.setItem(key, JSON.stringify({ version: version, round: round, completed: Boolean(completed) }));
            return 1;
        } catch (error) {
            return 0;
        }
    }
});
