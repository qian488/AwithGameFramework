using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TrunkDuel.Application.Journey;
using TrunkDuel.Application.Realm;

namespace TrunkDuel.Application.TrunkDuel
{
    public sealed partial class DuelProfileStore
    {
        public Task<JourneyOverview> JourneyAsync(string name, JourneyCatalog catalog, RealmCatalog realm, bool coopFirstClear,
            CancellationToken token = default) => WithProfileAsync(name, (_, save, _) =>
                Task.FromResult(BuildJourney(catalog, save, CurrentJourneyFacts(save, realm, coopFirstClear))), token,
                persistNormalization: false);

        public Task<JourneyOverview> CompleteJourneyChapterAsync(string name, JourneyCatalog catalog, RealmCatalog realm,
            bool coopFirstClear, int chapterId, CancellationToken token = default) =>
            WithProfileAsync(name, async (_, save, store) =>
            {
                var facts = CurrentJourneyFacts(save, realm, coopFirstClear);
                if (save.JourneyMail.ContainsKey(chapterId)) return BuildJourney(catalog, save, facts);
                var chapter = catalog.Chapters.FirstOrDefault(item => item.Id == chapterId)
                    ?? throw new ArgumentException("Unknown Main Journey chapter.", nameof(chapterId));
                if (catalog.Chapters.TakeWhile(item => item.Id != chapterId).Any(item => !save.JourneyMail.ContainsKey(item.Id)))
                    throw new InvalidOperationException("Complete the preceding chapter first.");
                if (chapter.Progress(facts) < chapter.Target)
                    throw new InvalidOperationException("The Main Journey objective is incomplete.");

                save.JourneyMail.Add(chapterId, new JourneyMail
                {
                    ChapterId = chapterId, Title = chapter.Title, Gold = chapter.Gold, Shards = chapter.Shards
                });
                await SaveAsync(store, save, token).ConfigureAwait(false);
                return BuildJourney(catalog, save, facts);
            }, token, persistNormalization: false);

        public Task<JourneyOverview> ReadJourneyMailAsync(string name, JourneyCatalog catalog, RealmCatalog realm,
            bool coopFirstClear, int chapterId, CancellationToken token = default) =>
            UpdateJourneyMailAsync(name, catalog, realm, coopFirstClear, chapterId, claim: false, token);

        public Task<JourneyOverview> ClaimJourneyMailAsync(string name, JourneyCatalog catalog, RealmCatalog realm,
            bool coopFirstClear, int chapterId, CancellationToken token = default) =>
            UpdateJourneyMailAsync(name, catalog, realm, coopFirstClear, chapterId, claim: true, token);

        private Task<JourneyOverview> UpdateJourneyMailAsync(string name, JourneyCatalog catalog, RealmCatalog realm,
            bool coopFirstClear, int chapterId, bool claim, CancellationToken token) => WithProfileAsync(name, async (_, save, store) =>
            {
                if (chapterId <= 0) throw new ArgumentOutOfRangeException(nameof(chapterId));
                if (!save.JourneyMail.TryGetValue(chapterId, out var mail))
                    throw new InvalidOperationException("Complete the chapter to receive this mail.");
                if (!mail.Read || (claim && !mail.Claimed))
                {
                    if (claim)
                    {
                        save.Gold = checked(save.Gold + mail.Gold);
                        save.Shards = checked(save.Shards + mail.Shards);
                        mail.Claimed = true;
                    }
                    mail.Read = true;
                    await SaveAsync(store, save, token).ConfigureAwait(false);
                }
                return BuildJourney(catalog, save, CurrentJourneyFacts(save, realm, coopFirstClear));
            }, token, persistNormalization: false);

        private static JourneyFacts CurrentJourneyFacts(ProfileSave save, RealmCatalog realm, bool coopFirstClear) =>
            new JourneyFacts(save.Receipts.Values.Count(receipt => receipt.Competitive != null), coopFirstClear,
                TotalRealmStars(realm, save.Realm));

        private static JourneyOverview BuildJourney(JourneyCatalog catalog, ProfileSave save, JourneyFacts facts)
        {
            var chapters = new List<JourneyChapterProgress>(catalog.Chapters.Count);
            bool unlocked = true;
            foreach (var chapter in catalog.Chapters)
            {
                bool delivered = save.JourneyMail.TryGetValue(chapter.Id, out var mail);
                chapters.Add(new JourneyChapterProgress
                {
                    Id = chapter.Id, Title = chapter.Title, Objective = chapter.Objective,
                    Progress = delivered ? chapter.Target : chapter.Progress(facts), Target = chapter.Target,
                    Gold = mail?.Gold ?? chapter.Gold, Shards = mail?.Shards ?? chapter.Shards,
                    Unlocked = unlocked, Delivered = delivered
                });
                unlocked &= delivered;
            }
            return new JourneyOverview
            {
                Chapters = chapters.ToArray(),
                Mail = save.JourneyMail.Values.OrderByDescending(mail => mail.ChapterId).Select(mail => new JourneyMail
                {
                    ChapterId = mail.ChapterId, Title = mail.Title, Gold = mail.Gold, Shards = mail.Shards,
                    Read = mail.Read, Claimed = mail.Claimed
                }).ToArray(),
                Gold = save.Gold, Shards = save.Shards, UnreadCount = save.JourneyMail.Values.Count(mail => !mail.Read)
            };
        }

        private async Task<byte[]> MigrateJourneyAsync(byte[] data, CancellationToken token)
        {
            var save = await Serializer.DeserializeAsync<ProfileSave>(data).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            Validate(save);
            ValidateCollection(save);
            ValidateActivityRewards(save);
            ValidateRealm(save);
            save.JourneyMail = new Dictionary<int, JourneyMail>();
            return await Serializer.SerializeAsync(save).ConfigureAwait(false);
        }

        private static void ValidateJourney(ProfileSave save)
        {
            if (save.JourneyMail == null || save.JourneyMail.Any(pair => pair.Key <= 0 || pair.Value == null ||
                pair.Value.ChapterId != pair.Key || string.IsNullOrWhiteSpace(pair.Value.Title) ||
                pair.Value.Gold < 0 || pair.Value.Shards < 0 || (pair.Value.Gold == 0 && pair.Value.Shards == 0) ||
                (pair.Value.Claimed && !pair.Value.Read)))
                throw new InvalidDataException("Invalid Main Journey inbox data.");
        }
    }
}
