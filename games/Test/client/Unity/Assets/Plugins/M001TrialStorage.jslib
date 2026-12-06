mergeInto(LibraryManager.library, {
    M001TrialProgress: function (trialId, stars) {
        try {
            var storage = window.localStorage;
            var key = 'awith.test.m001.trials';
            var progress = JSON.parse(storage.getItem(key) || '{}');
            if (!progress || typeof progress !== 'object' || Array.isArray(progress)) return 0;
            var valid = Object.keys(progress).every(function (id) {
                return /^[1-9][0-9]*$/.test(id) && Number.isInteger(progress[id]) && progress[id] >= 1 && progress[id] <= 3;
            });
            if (!valid) return 0;
            if (trialId > 0 && stars > (progress[trialId] || 0)) {
                progress[trialId] = stars;
                storage.setItem(key, JSON.stringify(progress));
            }
            var json = JSON.stringify(progress);
            var size = lengthBytesUTF8(json) + 1;
            var buffer = _malloc(size);
            stringToUTF8(json, buffer, size);
            return buffer;
        } catch (error) {
            return 0;
        }
    }
});
